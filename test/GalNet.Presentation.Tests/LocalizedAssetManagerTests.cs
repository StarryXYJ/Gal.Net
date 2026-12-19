using GalNet.Assets;
using GalNet.Assets.Provider;
using GalNet.Avalonia.GameHost;
using GalNet.Contracts.Builtins.Assets;
using GalNet.Core.Assets;
using GalNet.Core.I18n;

namespace GalNet.Presentation.Tests;

[TestFixture]
public sealed class LocalizedAssetManagerTests
{
    [Test]
    public async Task ResolvesAnyResourceTypeAtEachAcquire()
    {
        var root = Path.Combine(Path.GetTempPath(), $"galnet-localized-assets-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            await File.WriteAllBytesAsync(Path.Combine(root, "base.png"), [1]);
            await File.WriteAllTextAsync(Path.Combine(root, "base.png.meta"), """{"id":"base","type":"sprite","path":"base.png"}""");
            await File.WriteAllBytesAsync(Path.Combine(root, "english.png"), [2]);
            await File.WriteAllTextAsync(Path.Combine(root, "english.png.meta"), """{"id":"english","type":"sprite","path":"english.png"}""");
            using var source = new AssetManager([new LocalFileProvider(root, BuiltinResourceTypes.CreateCatalog())]);
            source.RegisterDecoder("sprite", new FileIdDecoder());
            var catalog = new ResourceAssetLocalizationCatalog([
                new("base", "zh-CN", new Dictionary<string, string> { ["en-US"] = "english" })
            ]);
            var culture = "en-US";
            var localized = new LocalizedAssetManager(source, catalog, () => culture, "zh-CN");

            using var english = await localized.AcquireAsync<FileIdAsset>("base");
            culture = "fr-FR";
            using var fallback = await localized.AcquireAsync<FileIdAsset>("base");

            Assert.Multiple(() =>
            {
                Assert.That(english!.AssetId, Is.EqualTo("english"));
                Assert.That(english.Value.Id, Is.EqualTo("english"));
                Assert.That(fallback!.AssetId, Is.EqualTo("base"));
            });
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    private sealed record FileIdAsset(string Id);

    private sealed class FileIdDecoder : IAssetDecoder<FileIdAsset>
    {
        public ValueTask<FileIdAsset?> DecodeAsync(IGameFile file, ReadOnlyMemory<byte> data, CancellationToken ct = default) =>
            ValueTask.FromResult<FileIdAsset?>(new(file.Id));
    }
}
