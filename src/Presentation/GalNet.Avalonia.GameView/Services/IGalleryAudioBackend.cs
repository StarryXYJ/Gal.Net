namespace GalNet.Avalonia.GameView.Services;

/// <summary>Host-owned audio preview; the Gallery service stops it before release.</summary>
public interface IGalleryAudioBackend : IDisposable
{
    bool IsPlaying { get; }
    bool IsFinished { get; }
    double PositionSeconds { get; }
    double DurationSeconds { get; }
    Exception? Error { get; }
    Task<double> GetDurationAsync(string path, CancellationToken cancellationToken);
    Task PlayAsync(string path, double seconds);
    void Pause();
    void Resume();
    void Stop();
}
