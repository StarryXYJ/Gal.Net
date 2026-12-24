namespace GalNet.Core.Assets;

/// <summary>Materializes a related set of resources with its original logical paths.</summary>
public interface IAssetFileSetMaterializer : IAsyncDisposable
{
    Task<AssetFileSetLease> AcquireAsync(string assetId, CancellationToken cancellationToken = default);
}

/// <summary>The entry path and all related files remain valid until the lease is disposed.</summary>
public sealed class AssetFileSetLease(string assetId, string entryPath, Action release) : IDisposable
{
    private Action? _release = release;
    public string AssetId { get; } = assetId;
    public string EntryPath { get; } = entryPath;
    public void Dispose() => Interlocked.Exchange(ref _release, null)?.Invoke();
}
