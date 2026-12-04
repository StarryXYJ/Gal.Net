using GalNet.Avalonia.GameView.Services;
using GalNet.Media.Miniaudio;

namespace GalNet.Avalonia.GameHost;

/// <summary>Owns a separate audio preview so Gallery does not disturb story playback.</summary>
public sealed class MiniaudioGalleryAudioBackend : IGalleryAudioBackend
{
    private readonly object _gate = new();
    private readonly List<Task> _durationTasks = [];
    private MiniaudioPreviewPlayer? _player;
    private bool _disposed;
    public bool IsPlaying => _player?.IsPlaying == true;
    public bool IsFinished => _player?.IsFinished == true;
    public double PositionSeconds => _player?.PositionSeconds ?? 0;
    public double DurationSeconds => _player?.DurationSeconds ?? 0;
    public Exception? Error => _player?.Error;
    public Task<double> GetDurationAsync(string path, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var work = Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                using var decoder = new MiniaudioDecoder(path);
                return decoder.DurationSeconds;
            }, cancellationToken);
            _durationTasks.RemoveAll(task => task.IsCompleted);
            _durationTasks.Add(work);
            return work;
        }
    }
    public Task PlayAsync(string path, double seconds)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return (_player ??= new MiniaudioPreviewPlayer()).PlayAsync(path, seconds);
    }
    public void Pause() => _player?.Pause();
    public void Resume() => _player?.Resume();
    public void Stop() => _player?.Stop();
    public void Dispose()
    {
        Task[] durationTasks;
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            durationTasks = _durationTasks.ToArray();
        }
        try { _player?.Dispose(); }
        finally
        {
            // Native probes own their decoders until they finish; their exceptions are observed by callers.
            Task.WhenAll(durationTasks.Select(task => task.ContinueWith(_ => { }, TaskScheduler.Default))).GetAwaiter().GetResult();
        }
    }
}
