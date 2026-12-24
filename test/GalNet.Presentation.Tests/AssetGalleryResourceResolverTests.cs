using GalNet.Assets;
using GalNet.Assets.Provider;
using GalNet.Avalonia.GameView.Services;
using GalNet.Contracts.Builtins.Assets;
using GalNet.Contracts.Builtins.Gallery;
using GalNet.Core.Assets;
using GalNet.Core.I18n;

namespace GeneralTest.Presentation;

public sealed class AssetGalleryResourceResolverTests
{
    [Test]
    public async Task Resolver_materializes_media_acquired_from_the_asset_manager()
    {
        var root = Path.Combine(Path.GetTempPath(), $"galnet-gallery-resolver-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            await File.WriteAllBytesAsync(Path.Combine(root, "opening.png"), [1, 2, 3]);
            await File.WriteAllTextAsync(Path.Combine(root, "opening.png.meta"), """{"id":"asset-opening","type":"sprite","path":"opening.png","filter":"bilinear","compress":"none"}""");
            var gallery = GalleryCatalog.Create(new GalleryConfiguration
            {
                Types = [new GalleryTypeRegistration { TypeId = "cg", ResourceTypeId = "sprite" }],
                Items = [new GalleryItem { Id = 1, TypeId = "cg", ResourceId = "asset-opening" }]
            });

            using var assets = new AssetManager([new LocalFileProvider(root, BuiltinResourceTypes.CreateCatalog())]);
            using var resolver = await AssetGalleryResourceResolver.CreateAsync(assets, gallery);
            var path = resolver.ResolvePath("asset-opening");

            Assert.That(path, Is.Not.Null);
            Assert.That(await File.ReadAllBytesAsync(path!), Is.EqualTo(new byte[] { 1, 2, 3 }));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Test]
    public async Task Resolver_selects_preloaded_audio_variant_using_the_current_language()
    {
        var root = Path.Combine(Path.GetTempPath(), $"galnet-gallery-localized-audio-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            await File.WriteAllBytesAsync(Path.Combine(root, "voice.ogg"), [1]);
            await File.WriteAllTextAsync(Path.Combine(root, "voice.ogg.meta"), """{"id":"voice-base","type":"audio"}""");
            await File.WriteAllBytesAsync(Path.Combine(root, "voice.en-US.ogg"), [2]);
            await File.WriteAllTextAsync(Path.Combine(root, "voice.en-US.ogg.meta"), """{"id":"voice-en","type":"audio"}""");
            await File.WriteAllBytesAsync(Path.Combine(root, "voice.ja-JP.ogg"), [3]);
            await File.WriteAllTextAsync(Path.Combine(root, "voice.ja-JP.ogg.meta"), """{"id":"voice-ja","type":"audio"}""");
            var gallery = GalleryCatalog.Create(new GalleryConfiguration
            {
                Types = [new GalleryTypeRegistration { TypeId = "music", ResourceTypeId = "audio" }],
                Items = [new GalleryItem { Id = 1, TypeId = "music", ResourceId = "voice-base" }]
            });
            var catalog = new ResourceAssetLocalizationCatalog([
                new("voice-base", "en-US", new Dictionary<string, string> { ["ja-JP"] = "voice-ja" })
            ]);
            var culture = "en-US";
            using var assets = new AssetManager([new LocalFileProvider(root, BuiltinResourceTypes.CreateCatalog())]);
            using var resolver = await AssetGalleryResourceResolver.CreateAsync(assets, gallery,
                resolveResourceId: id => catalog.ResolveAssetId(id, culture, "en-US"),
                additionalResourceIds: ["voice-ja"]);

            var englishPath = resolver.ResolvePath("voice-base");
            culture = "ja-JP";
            var japanesePath = resolver.ResolvePath("voice-base");

            Assert.That(await File.ReadAllBytesAsync(englishPath!), Is.EqualTo(new byte[] { 1 }));
            Assert.That(await File.ReadAllBytesAsync(japanesePath!), Is.EqualTo(new byte[] { 3 }));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }
}
