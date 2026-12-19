using GalNet.Core.Assets;
using GalNet.Core.I18n;

namespace GalNet.Avalonia.GameHost;

/// <summary>Resolves logical resource IDs at each new materialization while leaving lease ownership to the shared source.</summary>
public sealed class LocalizedAssetFileMaterializer(
    IAssetFileMaterializer source,
    ResourceAssetLocalizationCatalog catalog,
    Func<string> currentCulture,
    string defaultCulture) : IAssetFileMaterializer
{
    public Task<AssetFileLease> AcquireAsync(string assetId, CancellationToken cancellationToken = default)
    {
        var resolvedId = catalog.ResolveAssetId(assetId, currentCulture(), defaultCulture);
        return source.AcquireAsync(resolvedId, cancellationToken);
    }

    public void Dispose() { }
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
