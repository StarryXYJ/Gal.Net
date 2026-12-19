using GalNet.Editor.Services;

namespace GalNet.Editor.Tests;

[TestFixture]
public sealed class ResourceLocalizationFileNameScannerTests
{
    [TestCase("Audio/voice.en-US.ogg", "Audio/voice.ogg", "en-US")]
    [TestCase("Audio/ja-JP/voice.ogg", "Audio/voice.ogg", "ja-JP")]
    [TestCase("Audio/ja-JP/voice.en-US.ogg", "Audio/voice.ogg", "en-US")]
    [TestCase("Audio/voice.ogg", "Audio/voice.ogg", null)]
    public void IdentifiesLogicalPathAndPrefersFilenameCulture(string path, string logicalPath, string? culture)
    {
        var identity = ResourceLocalizationFileNameScanner.Identify(path);

        Assert.That(identity.LogicalPath, Is.EqualTo(logicalPath));
        Assert.That(identity.Culture, Is.EqualTo(culture));
    }
}
