using GalNet.Core.I18n;

namespace GalNet.Core.Tests.I18n;

[TestFixture]
public sealed class ResourceAssetLocalizationCatalogTests
{
    [Test]
    public void ResolveUsesRequestedCultureParentsThenProjectDefaultAndBaseAsset()
    {
        var catalog = new ResourceAssetLocalizationCatalog([
            new("base", "zh-CN", new Dictionary<string, string>
            {
                ["en-US"] = "english",
                ["ja-JP"] = "japanese"
            })
        ]);

        Assert.Multiple(() =>
        {
            Assert.That(catalog.ResolveAssetId("base", "en-US", "zh-CN"), Is.EqualTo("english"));
            Assert.That(catalog.ResolveAssetId("base", "ja-JP", "zh-CN"), Is.EqualTo("japanese"));
            Assert.That(catalog.ResolveAssetId("base", "fr-CA", "en-US"), Is.EqualTo("english"));
            Assert.That(catalog.ResolveAssetId("base", "fr-CA", "zh-CN"), Is.EqualTo("base"));
            Assert.That(catalog.ResolveAssetId("unmapped", "en-US", "zh-CN"), Is.EqualTo("unmapped"));
        });
    }

    [Test]
    public void ResolveUsesParentCultureBeforeProjectDefault()
    {
        var catalog = new ResourceAssetLocalizationCatalog([
            new("base", "zh-CN", new Dictionary<string, string>
            {
                ["en"] = "english-parent",
                ["fr-FR"] = "french"
            })
        ]);

        Assert.That(catalog.ResolveAssetId("base", "en-AU", "fr-FR"), Is.EqualTo("english-parent"));
    }

    [Test]
    public void CatalogRoundTripsAndRejectsInvalidResourceReferences()
    {
        var catalog = new ResourceAssetLocalizationCatalog([
            new("base", "zh-CN", new Dictionary<string, string> { ["en-US"] = "english" })
        ]);

        Assert.That(ResourceAssetLocalizationCatalog.Parse(catalog.ToJson()).ResolveAssetId("base", "en-US", "zh-CN"), Is.EqualTo("english"));
        Assert.That(() => catalog.ValidateResources([("base", "image"), ("english", "image")]), Throws.Nothing);
        Assert.That(() => catalog.ValidateResources([("base", "image"), ("english", "audio")]), Throws.TypeOf<InvalidDataException>());
        Assert.That(() => catalog.ValidateResources([("base", "image")]), Throws.TypeOf<InvalidDataException>());
        Assert.That(() => ResourceAssetLocalizationCatalog.Parse("""{"version":1,"entries":[{"assetId":"a","baseCulture":"en-US","variants":{"EN-us":"b"}}]}"""),
            Throws.TypeOf<InvalidDataException>());
    }
}
