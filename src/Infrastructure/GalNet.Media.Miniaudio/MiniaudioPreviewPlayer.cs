using GalNet.Media.Audio;

namespace GalNet.Media.Miniaudio;

/// <summary>A single streaming preview. Decoder I/O and seeks never run on the audio callback.</summary>
public sealed class MiniaudioPreviewPlayer : IDisposable
{
    private readonly object _gate = new();
    private readonly IAudioOutput _output;
    private readonly List<Task> _work = [];
    private readonly System.Collections.Concurrent.ConcurrentQueue<Exception> _cleanupErrors = new();
    private CancellationTokenSource? _loading;
    private Playback? _playback;
    private bool _disposed;

    public MiniaudioPreviewPlayer() : this(new MiniaudioOutput()) { }
    public MiniaudioPreviewPlayer(IAudioOutput output)
    {
        _output = output;
        try { _output.Start(Render); }
        catch { _output.Dispose(); throw; }
    }

    public bool IsPlaying => Volatile.Read(ref _playback) is { Paused: false } playback && !playback.Source.IsFinished;
    public bool IsFinished => Volatile.Read(ref _playback)?.Source.IsFinished == true;
    public double PositionSeconds => Volatile.Read(ref _playback) is { } playback
        ? playback.Offset + Interlocked.Read(ref playback.Samples) / (2d * PcmMixer.SampleRate) : 0;
    public double DurationSeconds => Volatile.Read(ref _playback)?.Source.DurationSeconds ?? 0;
    public Exception? Error => Volatile.Read(ref _playback)?.Source.Error;

    public Task PlayAsync(string path, double positionSeconds)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (!double.IsFinite(positionSeconds) || positionSeconds < 0) throw new ArgumentOutOfRangeException(nameof(positionSeconds));
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            _loading?.Cancel();
            var cancel = new CancellationTokenSource();
            _loading = cancel;
            Retire(Interlocked.Exchange(ref _playback, null));
            var work = Task.Run(() => LoadAsync(path, positionSeconds, cancel));
            _work.RemoveAll(task => task.IsCompleted);
            _work.Add(work);
            return work;
        }
    }

    private async Task LoadAsync(string path, double seconds, CancellationTokenSource cancel)
    {
        StreamingAudioSource? source = null;
        try
        {
            cancel.Token.ThrowIfCancellationRequested();
            var decoder = new MiniaudioDecoder(path);
            try { if (seconds > 0) decoder.Seek(Math.Min(seconds, decoder.DurationSeconds)); }
            catch { decoder.Dispose(); throw; }
            source = new StreamingAudioSource(decoder, cancel.Token);
            await source.PrepareAsync(cancel.Token).ConfigureAwait(false);
            lock (_gate)
            {
                cancel.Token.ThrowIfCancellationRequested();
                if (_disposed || !ReferenceEquals(_loading, cancel)) return;
                var playback = new Playback(source, Math.Min(seconds, source.DurationSeconds));
                Volatile.Write(ref _playback, playback);
                source = null;
            }
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { }
        finally
        {
            try
            {
                if (source is not null) await source.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception error) { _cleanupErrors.Enqueue(error); }
            finally
            {
                lock (_gate) if (ReferenceEquals(_loading, cancel)) _loading = null;
                cancel.Dispose();
            }
        }
    }

    public void Pause() { if (Volatile.Read(ref _playback) is { } playback) playback.Paused = true; }
    public void Resume() { if (Volatile.Read(ref _playback) is { } playback) playback.Paused = false; }

    public void Stop()
    {
        lock (_gate)
        {
            _loading?.Cancel();
            Retire(Interlocked.Exchange(ref _playback, null));
        }
    }

    private void Retire(Playback? playback)
    {
        if (playback is null) return;
        var work = RetireAsync(playback.Source);
        _work.RemoveAll(task => task.IsCompleted);
        _work.Add(work);
    }

    private async Task RetireAsync(StreamingAudioSource source)
    {
        try { await source.DisposeAsync().ConfigureAwait(false); }
        catch (Exception error) { _cleanupErrors.Enqueue(error); }
    }

    private void Render(Span<float> samples)
    {
        samples.Clear();
        var playback = Volatile.Read(ref _playback);
        if (playback is null || playback.Paused) return;
        var count = playback.Source.Read(samples);
        Interlocked.Add(ref playback.Samples, count);
    }

    public void Dispose()
    {
        Task[] work;
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            _loading?.Cancel();
            Retire(Interlocked.Exchange(ref _playback, null));
            work = _work.Where(task => !task.IsCompleted).ToArray();
        }
        try { _output.Dispose(); }
        catch (Exception error) { _cleanupErrors.Enqueue(error); }
        Task.WhenAll(work.Select(task => task.ContinueWith(_ => { }, TaskScheduler.Default))).GetAwaiter().GetResult();
        if (!_cleanupErrors.IsEmpty) throw new AggregateException("Audio preview cleanup failed.", _cleanupErrors);
    }

    private sealed class Playback(StreamingAudioSource source, double offset)
    {
        private int _paused;
        public StreamingAudioSource Source { get; } = source;
        public double Offset { get; } = offset;
        public long Samples;
        public bool Paused { get => Volatile.Read(ref _paused) != 0; set => Volatile.Write(ref _paused, value ? 1 : 0); }
    }
}
