namespace GalNet.Storage.FileSystem;

/// <summary>Owns the exclusive write lease for a player profile, including at most one open player session.</summary>
public sealed class FilePlayerProfile : IDisposable
{
    private readonly FileStream _lease;
    private readonly object _gate = new();
    private bool _sessionOpen;
    private bool _disposed;

    private FilePlayerProfile(string directoryPath, FileStream lease)
    {
        DirectoryPath = directoryPath;
        _lease = lease;
    }

    public string DirectoryPath { get; }

    public static FilePlayerProfile Acquire(string profileDirectory)
    {
        var path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(profileDirectory));
        Directory.CreateDirectory(path);
        try
        {
            // Keep the lock file in place so contenders always open the same file on Unix.
            var lease = new FileStream(Path.Combine(path, "profile.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            return new(path, lease);
        }
        catch (IOException error) when (OperatingSystem.IsWindows()
            ? (error.HResult & 0xffff) is 32 or 33
            : (error.HResult & 0xffff) is 11 or 35)
        {
            throw new PlayerProfileInUseException(path, error);
        }
    }

    internal void BeginSession()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_sessionOpen) throw new PlayerProfileInUseException(DirectoryPath);
            _sessionOpen = true;
        }
    }

    internal void EndSession()
    {
        lock (_gate)
        {
            _sessionOpen = false;
            if (_disposed) _lease.Dispose();
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            if (!_sessionOpen) _lease.Dispose();
        }
    }
}

public sealed class PlayerProfileInUseException(string profileDirectory, IOException? innerException = null)
    : IOException($"The player profile is already in use: {profileDirectory}", innerException);
