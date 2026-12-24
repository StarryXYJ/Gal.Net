using GalNet.Core.Assets;

namespace GalNet.Assets;

/// <summary>Materializes file-set members under an owned directory while leases are active.</summary>
public sealed class AssetFileSetMaterializer(IAssetManager assets, string? cacheDirectory = null) : IAssetFileSetMaterializer
{
    private readonly object _gate = new();
    private readonly SemaphoreSlim _loadGate = new(1, 1);
    private readonly CancellationTokenSource _shutdown = new();
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.OrdinalIgnoreCase);
    private readonly string _directory = Path.Combine(Path.GetFullPath(cacheDirectory ?? Path.GetTempPath()), "GalNet", "FileSets", Guid.NewGuid().ToString("N"));
    private bool _disposed;
    private bool _drained;
    private Task? _disposeTask;

    public async Task<AssetFileSetLease> AcquireAsync(string assetId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(assetId);
        assetId = assetId.Trim();
        CancellationTokenSource cancellation;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _shutdown.Token);
        }
        using (cancellation)
        {
            await _loadGate.WaitAsync(cancellation.Token).ConfigureAwait(false);
            string? directory = null;
            try
            {
                lock (_gate)
                {
                    ObjectDisposedException.ThrowIf(_disposed, this);
                    if (_entries.TryGetValue(assetId, out var existing)) return Lease(assetId, existing);
                }
                var entry = await assets.GetFileAsync(assetId, cancellation.Token).ConfigureAwait(false)
                    ?? throw new FileNotFoundException($"Asset '{assetId}' was not found.");
                if (entry.Metadata is not AssetFileSetMeta metadata || !metadata.DependenciesComplete || metadata.Files is null)
                    throw new InvalidDataException($"Asset '{assetId}' does not contain a complete file set.");
                var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var files = new List<(string Path, string Id)>();
                foreach (var item in metadata.Files)
                {
                    if (item is null || string.IsNullOrWhiteSpace(item.AssetId)) throw new InvalidDataException("File-set member has no identity.");
                    var relative = ValidatePath(item.Path);
                    if (!paths.Add(relative)) throw new InvalidDataException($"Duplicate file-set path '{relative}'.");
                    files.Add((relative, item.AssetId.Trim()));
                    if (!item.AssetId.Trim().Equals(assetId, StringComparison.OrdinalIgnoreCase)) ids.Add(item.AssetId.Trim());
                }
                var entryFiles = files.Where(item => item.Id.Equals(assetId, StringComparison.OrdinalIgnoreCase)).ToArray();
                if (entryFiles.Length != 1) throw new InvalidDataException("File-set entry must occur exactly once in its mapping.");
                var entryPath = entryFiles[0].Path;
                if (entry is not IAssetOverrideFile { IsResourceOverride: true } && !entryPath.Equals(ValidatePath(entry.Path), StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("File-set entry path does not match its resource.");
                if (metadata.Dependencies is null || metadata.Dependencies.Any(item => item is null || string.IsNullOrWhiteSpace(item.AssetId)) ||
                    !ids.SetEquals(metadata.Dependencies.Select(item => item.AssetId.Trim())))
                    throw new InvalidDataException("File-set dependencies do not match the file mapping.");

                directory = Path.Combine(_directory, Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(directory);
                foreach (var (relative, id) in files)
                {
                    cancellation.Token.ThrowIfCancellationRequested();
                    using var content = await assets.AcquireAsync<byte[]>(id, cancellation.Token).ConfigureAwait(false)
                        ?? throw new InvalidDataException($"File-set resource '{id}' could not be loaded.");
                    var target = Path.Combine(directory, relative.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    await File.WriteAllBytesAsync(target, content.Value, cancellation.Token).ConfigureAwait(false);
                }
                lock (_gate)
                {
                    cancellation.Token.ThrowIfCancellationRequested();
                    ObjectDisposedException.ThrowIf(_disposed, this);
                    var created = new Entry(directory, Path.Combine(directory, entryPath.Replace('/', Path.DirectorySeparatorChar)));
                    _entries.Add(assetId, created);
                    directory = null;
                    return Lease(assetId, created);
                }
            }
            finally
            {
                try { if (directory is not null && Directory.Exists(directory)) Directory.Delete(directory, recursive: true); }
                finally { _loadGate.Release(); }
            }
        }
    }

    private static string ValidatePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.StartsWith('/') || path.StartsWith('\\') || path.Contains(':') || path.Contains('\0'))
            throw new InvalidDataException("File-set paths must be non-empty and relative.");
        var normalized = path.Replace('\\', '/');
        var segments = normalized.Split('/');
        if (segments.Any(InvalidSegment))
            throw new InvalidDataException($"Invalid file-set path '{path}'.");
        return normalized;
    }

    private static bool InvalidSegment(string segment)
    {
        // Reject Windows aliases on every platform so a PAK has the same meaning everywhere.
        if (segment.Length == 0 || segment is "." or ".." || segment.EndsWith(' ') || segment.EndsWith('.') ||
            segment.Any(ch => ch < 32 || "<>:\"|?*".Contains(ch))) return true;
        var stem = segment.Split('.')[0];
        return stem.Equals("CON", StringComparison.OrdinalIgnoreCase) || stem.Equals("PRN", StringComparison.OrdinalIgnoreCase) ||
               stem.Equals("AUX", StringComparison.OrdinalIgnoreCase) || stem.Equals("NUL", StringComparison.OrdinalIgnoreCase) ||
               (stem.Length == 4 && (stem.StartsWith("COM", StringComparison.OrdinalIgnoreCase) ||
                                     stem.StartsWith("LPT", StringComparison.OrdinalIgnoreCase)) && stem[3] is >= '1' and <= '9');
    }

    private AssetFileSetLease Lease(string id, Entry entry)
    {
        entry.References++;
        return new AssetFileSetLease(id, entry.Path, () => Release(id, entry));
    }
    private void Release(string id, Entry entry)
    {
        lock (_gate)
        {
            if (--entry.References != 0) return;
            _entries.Remove(id);
            Directory.Delete(entry.Directory, recursive: true);
            RemoveEmptyDirectory();
        }
    }
    public ValueTask DisposeAsync()
    {
        lock (_gate)
        {
            if (_disposeTask is not null) return new ValueTask(_disposeTask);
            _disposed = true;
            _shutdown.Cancel();
            return new ValueTask(_disposeTask = Task.Run(DrainAsync));
        }
    }
    private async Task DrainAsync()
    {
        await _loadGate.WaitAsync().ConfigureAwait(false);
        try
        {
            lock (_gate) { _drained = true; RemoveEmptyDirectory(); }
            _shutdown.Dispose();
        }
        finally { _loadGate.Release(); }
    }
    private void RemoveEmptyDirectory()
    {
        if (_drained && _entries.Count == 0 && Directory.Exists(_directory)) Directory.Delete(_directory);
    }
    private sealed class Entry(string directory, string path)
    {
        public string Directory { get; } = directory;
        public string Path { get; } = path;
        public int References { get; set; }
    }
}
