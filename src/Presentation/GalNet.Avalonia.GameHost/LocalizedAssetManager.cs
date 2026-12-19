using GalNet.Core.Assets;
using GalNet.Core.I18n;

namespace GalNet.Avalonia.GameHost;

/// <summary>Resolves localized logical IDs before asset lookup while borrowing the underlying manager.</summary>
public sealed class LocalizedAssetManager(
    IAssetManager source,
    ResourceAssetLocalizationCatalog catalog,
    Func<string> currentCulture,
    string defaultCulture) : IAssetManager
{
    public Task<IGameFile?> GetFileAsync(string assetId, CancellationToken ct = default) =>
        source.GetFileAsync(Resolve(assetId), ct);

    public Task<IReadOnlyList<IGameFile>> GetFilesAsync(string? typeId = null, CancellationToken ct = default) =>
        source.GetFilesAsync(typeId, ct);

    public Task<AssetHandle<T>?> AcquireAsync<T>(string assetId, CancellationToken ct = default) where T : class =>
        source.AcquireAsync<T>(Resolve(assetId), ct);

    public Task<AssetHandle<T>?> AcquireByPathAsync<T>(string path, CancellationToken ct = default) where T : class =>
        source.AcquireByPathAsync<T>(path, ct);

    public void RegisterDecoder<T>(string resourceTypeId, IAssetDecoder<T> decoder) where T : class =>
        source.RegisterDecoder(resourceTypeId, decoder);

    public void RegisterProvider(IAssetProvider provider) => source.RegisterProvider(provider);

    public void Dispose() { }

    private string Resolve(string assetId) => catalog.ResolveAssetId(assetId, currentCulture(), defaultCulture);
}
