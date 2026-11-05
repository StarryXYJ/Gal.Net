using GalNet.Contracts.Builtins;
using GalNet.Contracts.Builtins.Scene;
using GalNet.Core.Entry;
using GalNet.Core.Primitives;
using GalNet.Core.Runtime;
using GalNet.Presentation.Abstractions.View;
using GalNet.Runtime.Logging;

namespace GalNet.Primitives.Builtins;

public sealed class TimelinePrimitiveInstance : PrimitiveInstance, IDisposable
{
    public BuiltinAudioModule? AudioModule { get; init; }
    private readonly object _gate = new();
    private readonly bool _restoring;
    private readonly IGameContext _runtime;
    private readonly IAnimationPresenter? _animationPresenter;
    private readonly ILayerPresenter? _layerPresenter;
    private readonly IEffectPresenter? _effectPresenter;
    private readonly IParticlePresenter? _particlePresenter;
    private readonly TimelineDefinition _timeline;
    private readonly CancellationToken _scopeCancellation;
    private readonly IndexedTimelineEvent[] _events;
    private readonly bool[] _notifiedEvents;
    private readonly CancellationTokenSource _presentationCancellation = new();
    private readonly SemaphoreSlim _notificationGate = new(1, 1);
    private int _resourcesDisposed;
    private volatile bool _skipRequested;
    private bool _skippable;
    private AnimationPlaybackInstance? _playback;
    private long _eventCycle;
    private long? _stopAfterCycle;
    private bool _catchUpDetached;
    private readonly TaskCompletionSource _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _skipEventsCompleted = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public override Task PresentationCompletion => _completion.Task;

    public TimelinePrimitiveInstance(IAnimationPresenter? animationPresenter, ILayerPresenter? layerPresenter,
        IEffectPresenter? effectPresenter, IParticlePresenter? particlePresenter, PrimitiveCreateContext context, TimelineOptions options)
        : this(context.Runtime, animationPresenter, layerPresenter, effectPresenter, particlePresenter,
            BuiltinRuntimeActions.CreateTimeline(options), context.BatchId, context.ScopeCancellation)
    { }

    public TimelinePrimitiveInstance(
        IGameContext runtime,
        IAnimationPresenter? animationPresenter,
        ILayerPresenter? layerPresenter,
        IEffectPresenter? effectPresenter,
        IParticlePresenter? particlePresenter,
        TimelineDefinition timeline,
        string? batchId,
        CancellationToken scopeCancellation, bool restoring = false)
        : base(batchId)
    {
        _restoring = restoring;
        _runtime = runtime;
        _animationPresenter = animationPresenter;
        _layerPresenter = layerPresenter;
        _effectPresenter = effectPresenter;
        _particlePresenter = particlePresenter;
        _timeline = timeline;
        _scopeCancellation = scopeCancellation;
        _skippable = timeline.Skippable;
        _events = timeline.Events
            .Select((item, index) => new IndexedTimelineEvent(index, item))
            .OrderBy(item => item.Event.Frame)
            .ThenBy(item => item.Index)
            .ToArray();
        _notifiedEvents = new bool[_events.Length];
        if (restoring)
            foreach (var item in _events.Where(item => item.Event.Frame <= 0 && item.Event.Execution != TimelineEventExecution.OnCompletion)) _notifiedEvents[item.Index] = true;
    }

    public override bool IsBlocking => _timeline.Blocking;
    public override bool IsSkippable
    {
        get
        {
            lock (_gate)
                return _skippable;
        }
    }

    protected override void OnDispatch()
    {
        AudioModule?.BindTimeline(_runtime, _timeline, _scopeCancellation);
        if (!_restoring) BuiltinRuntimeActions.ApplyTimelineStableState(_runtime, _timeline);
        _playback = _runtime.Scene().GetOrAddTransient(_timeline.PlaybackHandleId,
            id => new AnimationPlaybackInstance { Id = id, LoopMode = _timeline.LoopMode });
        if (_animationPresenter is null)
        {
            AudioModule?.CompleteTimeline(_runtime, _timeline, catchUp: true, initialLoop: _timeline.LoopMode != AnimationLoopMode.Once);
            if (_timeline.LoopMode == AnimationLoopMode.Once)
                BuiltinRuntimeActions.StopAnimationState(_runtime, _timeline.PlaybackHandleId);
            Dispose();
            _completion.TrySetResult();
            TryComplete();
            return;
        }

        _ = ObservePresentationAsync();
        _playback.PresentationCompletion = PresentationCompletion;
    }

    protected override void OnSkip()
    {
        lock (_gate)
        {
            if (!_skippable || IsCompleted)
                return;
            _skippable = false;
            _skipRequested = true;
            _presentationCancellation.Cancel();
        }

        if (_timeline.LoopMode != AnimationLoopMode.Once)
            BuiltinRuntimeActions.ApplyTimelineTerminalState(_runtime, _timeline);
        _ = CompleteSkipEventsAsync();
    }

    protected override void OnPlaybackModeChanged(PrimitiveInvocationMode mode)
    {
        if (mode == PrimitiveInvocationMode.CatchUp && !_timeline.Blocking && _timeline.LoopMode != AnimationLoopMode.Once)
        {
            _catchUpDetached = true;
            _presentationCancellation.Cancel();
            _animationPresenter?.CompleteAnimationImmediately(_timeline.PlaybackHandleId);
            return;
        }
        if (mode != PrimitiveInvocationMode.Normal && (_timeline.Blocking || _timeline.LoopMode == AnimationLoopMode.Once)) Skip();
    }

    protected override void OnCatchUpDispatch()
    {
        if (!_timeline.Skippable && _timeline.Blocking) { OnDispatch(); return; }
        AudioModule?.BindTimeline(_runtime, _timeline, _scopeCancellation);
        BuiltinRuntimeActions.ApplyTimelineStableState(_runtime, _timeline);
        AudioModule?.CompleteTimeline(_runtime, _timeline, catchUp: true, initialLoop: _timeline.LoopMode != AnimationLoopMode.Once);
        Dispose();
        _completion.TrySetResult();
        TryComplete();
    }

    private async Task ObservePresentationAsync()
    {
        try
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(
                _scopeCancellation,
                _presentationCancellation.Token);
            try { await NotifyEventsThroughFrameAsync(0, linked.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) when (_presentationCancellation.IsCancellationRequested && !_scopeCancellation.IsCancellationRequested) { }
            var result = _playback?.RequestedStop == AnimationStopMode.CompleteImmediately
                ? new TimelinePlayResult { Outcome = AnimationOutcome.Skipped }
                : await _animationPresenter!.PlayTimelineAsync(
                    _timeline, _scopeCancellation, async elapsedFrames =>
                    {
                        try { await NotifyPlaybackEventsAsync(elapsedFrames, linked.Token).ConfigureAwait(false); }
                        catch (OperationCanceledException) when (_presentationCancellation.IsCancellationRequested && !_scopeCancellation.IsCancellationRequested) { }
                        if (_skipRequested)
                        {
                            await _skipEventsCompleted.Task.ConfigureAwait(false);
                            _animationPresenter.CompleteAnimationImmediately(_timeline.PlaybackHandleId);
                        }
                        else if (_catchUpDetached)
                            _animationPresenter.CompleteAnimationImmediately(_timeline.PlaybackHandleId);
                    }).ConfigureAwait(false);
            if (_skipRequested && !_scopeCancellation.IsCancellationRequested)
                await _skipEventsCompleted.Task.ConfigureAwait(false);
            if (result.Outcome != AnimationOutcome.Replaced && !_skipRequested && !_catchUpDetached && !_scopeCancellation.IsCancellationRequested &&
                (_timeline.LoopMode == AnimationLoopMode.Once || _playback?.RequestedStop is not null || result.Outcome == AnimationOutcome.Skipped))
            {
                if (_timeline.LoopMode != AnimationLoopMode.Once)
                    BuiltinRuntimeActions.ApplyTimelineTerminalState(_runtime, _timeline);
                await NotifyRemainingEventsAsync(_scopeCancellation).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (_scopeCancellation.IsCancellationRequested || _presentationCancellation.IsCancellationRequested)
        { }
        catch (Exception error)
        { GameLog.Logger.Warning(error, "Animation timeline {PlaybackId} presentation failed", _timeline.PlaybackHandleId); }
        finally
        {
            lock (_gate)
            {
                _skippable = false;
            }
            FinishPlayback();
        }
    }

    private async Task NotifyEventsThroughFrameAsync(int frame, CancellationToken cancellationToken)
    {
        foreach (var item in _events.Where(item => item.Event.Frame <= frame && item.Event.Execution != TimelineEventExecution.OnCompletion))
            await NotifyEventAsync(item, cancellationToken).ConfigureAwait(false);
    }

    private async Task CompleteSkipEventsAsync()
    {
        try
        {
            await NotifyRemainingEventsAsync(_scopeCancellation).ConfigureAwait(false);
            _animationPresenter?.CompleteAnimationImmediately(_timeline.PlaybackHandleId);
            _skipEventsCompleted.TrySetResult();
        }
        catch (OperationCanceledException) when (_scopeCancellation.IsCancellationRequested)
        { _skipEventsCompleted.TrySetCanceled(_scopeCancellation); }
        catch (Exception error)
        { _skipEventsCompleted.TrySetException(error); }
    }

    private void FinishPlayback()
    {
        if (!_scopeCancellation.IsCancellationRequested && !_catchUpDetached) AudioModule?.CompleteTimeline(_runtime, _timeline, catchUp: false);
        AudioModule?.ReleaseTimeline(_timeline);
        _runtime.State.Update(() =>
        {
            if (!_catchUpDetached && _playback is not null && _runtime.Scene().TryGet<AnimationPlaybackInstance>(_timeline.PlaybackHandleId, out var current) && ReferenceEquals(current, _playback))
                BuiltinRuntimeActions.StopAnimationState(_runtime, _timeline.PlaybackHandleId);
        });
        Dispose();
        _completion.TrySetResult();
        TryComplete();
    }

    // The presenter supplies its own elapsed frame count before sampling tracks.
    // Events and values therefore share one monotonic playback clock, including stalls.
    private async Task NotifyPlaybackEventsAsync(double elapsedFrames, CancellationToken cancellationToken)
    {
        var cycleFrames = _timeline.LoopMode == AnimationLoopMode.PingPong
            ? _timeline.DurationFrames * 2d : _timeline.DurationFrames;
        var cycle = _timeline.LoopMode == AnimationLoopMode.Once || cycleFrames <= 0
            ? 0 : (long)(elapsedFrames / cycleFrames);
        if (_playback?.RequestedStop == AnimationStopMode.AfterIteration && _timeline.LoopMode != AnimationLoopMode.Once)
        {
            _stopAfterCycle ??= _eventCycle + 1;
            if (cycle >= _stopAfterCycle || cycleFrames <= 0)
            {
                _animationPresenter?.CompleteAnimationImmediately(_timeline.PlaybackHandleId);
                return;
            }
        }
        for (; _eventCycle < cycle; _eventCycle++)
        {
            await NotifyEventsThroughFrameAsync(_timeline.DurationFrames, cancellationToken).ConfigureAwait(false);
            lock (_gate)
                foreach (var item in _events.Where(item => item.Event.Execution == TimelineEventExecution.EachIteration))
                    _notifiedEvents[item.Index] = false;
        }
        var frame = _timeline.LoopMode == AnimationLoopMode.Once || cycleFrames <= 0
            ? elapsedFrames : elapsedFrames % cycleFrames;
        await NotifyEventsThroughFrameAsync((int)Math.Min(_timeline.DurationFrames, frame), cancellationToken).ConfigureAwait(false);
        var sampleFrame = _timeline.LoopMode == AnimationLoopMode.PingPong && frame > _timeline.DurationFrames ? 2 * _timeline.DurationFrames - frame : Math.Min(_timeline.DurationFrames, frame);
        AudioModule?.SampleTimeline(_runtime, _timeline, sampleFrame);
    }

    private async Task NotifyRemainingEventsAsync(CancellationToken cancellationToken)
    {
        foreach (var item in _events)
        {
            if (item.Event.Type is BuiltinEntryIds.BurstParticles or BuiltinEntryIds.PlayAudio)
                continue;
            await NotifyEventAsync(item, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task NotifyEventAsync(IndexedTimelineEvent item, CancellationToken cancellationToken)
    {
        await _notificationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            lock (_gate)
            {
                if (_notifiedEvents[item.Index]) return;
                _notifiedEvents[item.Index] = true;
            }
            try
            {
                if (item.Event.Type != BuiltinEntryIds.PlayAudio || InvocationMode == PrimitiveInvocationMode.Normal)
                    AudioModule?.ExecuteTimelineEvent(item.Event);
                await BuiltinRuntimeActions.NotifyTimelineEventAsync(
                    item.Event, _layerPresenter, _effectPresenter, _particlePresenter,
                    cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                lock (_gate) _notifiedEvents[item.Index] = false;
                throw;
            }
            catch (Exception error)
            {
                GameLog.Logger.Warning(error, "Animation timeline event {EntryType} presentation failed", item.Event.Type);
            }
        }
        finally { _notificationGate.Release(); }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _skippable = false;
            _skipRequested = true;
        }

        lock (_gate)
        {
            if (_resourcesDisposed != 0) return;
            _resourcesDisposed = 1;
            _presentationCancellation.Cancel();
            _presentationCancellation.Dispose();
            _notificationGate.Dispose();
        }
        GC.SuppressFinalize(this);
    }

    private sealed record IndexedTimelineEvent(int Index, TimelineEventDefinition Event);
}
