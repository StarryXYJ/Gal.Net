using GalNet.Avalonia.GameHost;
using GalNet.Core.Assets;
using GalNet.Core.I18n;

namespace GalNet.Presentation.Tests;

[TestFixture]
public sealed class LocalizedAssetFileMaterializerTests
{
    [Test]
    public async Task ResolvesEachNewLeaseUsingTheCurrentCulture()
    {
        var source = new RecordingMaterializer();
        var catalog = new ResourceAssetLocalizationCatalog([
            new("base", "zh-CN", new Dictionary<string, string> { ["en-US"] = "english" })
        ]);
        var culture = "en-US";
        var materializer = new LocalizedAssetFileMaterializer(source, catalog, () => culture, "zh-CN");

        using var english = await materializer.AcquireAsync("base");
        culture = "fr-FR";
        using var fallback = await materializer.AcquireAsync("base");

        Assert.That(source.RequestedIds, Is.EqualTo(new[] { "english", "base" }));
        Assert.That(english.AssetId, Is.EqualTo("english"));
        Assert.That(fallback.AssetId, Is.EqualTo("base"));
    }

    private sealed class RecordingMaterializer : IAssetFileMaterializer
    {
        public List<string> RequestedIds { get; } = [];
        public Task<AssetFileLease> AcquireAsync(string assetId, CancellationToken cancellationToken = default)
        {
            RequestedIds.Add(assetId);
            return Task.FromResult(new AssetFileLease(assetId, "audio", assetId, static () => { }));
        }
        public void Dispose() { }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
