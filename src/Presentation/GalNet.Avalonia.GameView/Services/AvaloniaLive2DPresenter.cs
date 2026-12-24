using GalNet.Assets;
using GalNet.Avalonia.GameView.Presentation;
using GalNet.Core.Assets;
using GalNet.Presentation.Abstractions.View;
using GalNet.Rendering.Scene;

namespace GalNet.Avalonia.GameView.Services;

/// <summary>Owns model instances and their file leases while scene frame sources remain visible.</summary>
public sealed class AvaloniaLive2DPresenter : ILive2DPresenter, IAsyncDisposable
{
    private readonly object _gate = new();
    private readonly Dictionary<string, Playback> _active = new(StringComparer.Ordinal);
    private readonly HashSet<Task> _running = [];
    private readonly ILive2DBackend _backend;
    private readonly IAssetFileSetMaterializer _files;
    private readonly GamePresentationState _state;
    private readonly IAvaloniaUiDispatcher _dispatcher;
    private bool _disposed;
    private Exception? _failure;
    private Task? _disposeTask;

    public AvaloniaLive2DPresenter(IAssetManager assets, GamePresentationState state, ILive2DBackend backend,
        IAvaloniaUiDispatcher? dispatcher = null, IAssetFileSetMaterializer? files = null)
    {
        _state = state;
        _backend = backend;
        _dispatcher = dispatcher ?? AvaloniaUiDispatcher.Instance;
        _files = files ?? new AssetFileSetMaterializer(assets);
        _backend.Failed += OnBackendFailed;
    }

    public async Task ShowAsync(LayerRenderRequest layer, string? expression, CancellationToken cancellationToken = default)
    {
        var playback = new Playback(layer, _dispatcher);
        Task run;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_failure is not null) throw new InvalidOperationException("The Live2D backend has failed.", _failure);
            if (_active.TryGetValue(layer.HandleId, out var previous)) previous.Stop();
            _active[layer.HandleId] = playback;
            run = RunAsync(playback, expression, cancellationToken);
            _running.Add(run);
        }
        _ = run.ContinueWith(completed => { lock (_gate) _running.Remove(completed); }, CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        await playback.Ready.Task.ConfigureAwait(false);
    }

    private async Task RunAsync(Playback playback, string? expression, CancellationToken cancellationToken)
    {
        AssetFileSetLease? lease = null;
        ILive2DModel? model = null;
        using var scope = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, playback.StopSource.Token);
        using var cancellation = scope.Token.Register(playback.Stop);
        try
        {
            await _dispatcher.InvokeAsync(() =>
            {
                lock (_gate)
                {
                    if (!scope.IsCancellationRequested && _active.GetValueOrDefault(playback.Layer.HandleId) == playback)
                    {
                        _state.SetLayer(playback.Layer.HandleId, playback.Item, playback.Layer.Overlay);
                        playback.Item = _state.Layers.Concat(_state.OverlayLayers).First(item => item.HandleId == playback.Layer.HandleId);
                    }
                }
                return Task.CompletedTask;
            }).ConfigureAwait(false);
            scope.Token.ThrowIfCancellationRequested();
            // Providers may synchronously decompress and verify PAK resources before their
            // first asynchronous wait. Keep that work off the UI thread on first show.
            lease = await Task.Run(() => _files.AcquireAsync(playback.Layer.AssetId, scope.Token), scope.Token).ConfigureAwait(false);
            model = await _backend.LoadAsync(lease.EntryPath, playback.Frames.Publish, scope.Token).ConfigureAwait(false);
            if (expression is not null) await model.SetExpressionAsync(expression, scope.Token).ConfigureAwait(false);
            scope.Token.ThrowIfCancellationRequested();
            playback.Ready.TrySetResult(model);
            await playback.End.Task.ConfigureAwait(false);
        }
        catch (OperationCanceledException error) { playback.Ready.TrySetCanceled(error.CancellationToken); }
        catch (Exception error) { playback.Ready.TrySetException(error); }
        finally
        {
            playback.Stop();
            await _dispatcher.InvokeAsync(() =>
            {
                var item = _state.Layers.Concat(_state.OverlayLayers).FirstOrDefault(value => value.HandleId == playback.Layer.HandleId);
                if (ReferenceEquals(item?.FrameSource, playback.Frames.Frames)) _state.HideLayer(playback.Layer.HandleId);
                return Task.CompletedTask;
            }).ConfigureAwait(false);
            playback.Frames.Dispose();
            try { if (model is not null) await model.DisposeAsync().ConfigureAwait(false); }
            finally
            {
                lease?.Dispose();
                lock (_gate) if (_active.GetValueOrDefault(playback.Layer.HandleId) == playback) _active.Remove(playback.Layer.HandleId);
                playback.StopSource.Dispose();
            }
        }
    }

    public async Task SetExpressionAsync(string handleId, string expression, CancellationToken cancellationToken = default) =>
        await (await ModelAsync(handleId, cancellationToken).ConfigureAwait(false)).SetExpressionAsync(expression, cancellationToken).ConfigureAwait(false);

    public async Task PlayMotionAsync(string handleId, string group, int index, CancellationToken cancellationToken = default) =>
        await (await ModelAsync(handleId, cancellationToken).ConfigureAwait(false)).PlayMotionAsync(group, index, cancellationToken).ConfigureAwait(false);

    private Task<ILive2DModel> ModelAsync(string id, CancellationToken token)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_failure is not null) throw new InvalidOperationException("The Live2D backend has failed.", _failure);
            return (_active.GetValueOrDefault(id) ?? throw new InvalidOperationException($"Live2D layer '{id}' is not active.")).Ready.Task.WaitAsync(token);
        }
    }

    private void OnBackendFailed(Exception error)
    {
        lock (_gate)
        {
            _failure ??= error;
            foreach (var playback in _active.Values) playback.Stop();
        }
        Serilog.Log.Error(error, "Live2D backend failed");
    }

    public ValueTask DisposeAsync()
    {
        lock (_gate) return new ValueTask(_disposeTask ??= DisposeCoreAsync());
    }

    private async Task DisposeCoreAsync()
    {
        Task[] running;
        lock (_gate)
        {
            _disposed = true;
            _backend.Failed -= OnBackendFailed;
            foreach (var playback in _active.Values) playback.Stop();
            running = _running.ToArray();
        }
        await Task.WhenAll(running).ConfigureAwait(false);
        await _files.DisposeAsync().ConfigureAwait(false);
    }

    private sealed class Playback
    {
        private readonly IAvaloniaUiDispatcher _dispatcher;
        private int _notificationPending;
        public LayerRenderRequest Layer { get; }
        public Live2DFrameSource Frames { get; } = new();
        public CancellationTokenSource StopSource { get; } = new();
        public TaskCompletionSource<ILive2DModel> Ready { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource End { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public SceneLayerItem Item { get; set; }

        public Playback(LayerRenderRequest layer, IAvaloniaUiDispatcher dispatcher)
        {
            Layer = layer;
            _dispatcher = dispatcher;
            Item = new SceneLayerItem
            {
                HandleId = layer.HandleId, FrameSource = Frames.Frames, X = layer.Transform.X, Y = layer.Transform.Y,
                RotationDegrees = layer.Transform.RotationDegrees, ScaleX = layer.Transform.ScaleX, ScaleY = layer.Transform.ScaleY,
                Z = layer.Z, Opacity = layer.Opacity, DisplayMode = layer.DisplayMode
            };
            Frames.Frames.Disposed += Stop;
            Frames.Frames.FrameChanged += OnFrameChanged;
        }

        public void Stop()
        {
            if (End.TrySetResult()) StopSource.Cancel();
        }

        private void OnFrameChanged()
        {
            if (Interlocked.Exchange(ref _notificationPending, 1) != 0) return;
            _dispatcher.Dispatch(() =>
            {
                Interlocked.Exchange(ref _notificationPending, 0);
                if (!End.Task.IsCompleted) Item.NotifyFrameChanged();
            });
        }
    }
}
