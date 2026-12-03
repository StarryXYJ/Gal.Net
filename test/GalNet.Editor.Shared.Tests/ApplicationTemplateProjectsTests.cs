using GalNet.Editor.Shared.Services;
using NUnit.Framework;

namespace GalNet.Editor.Shared.Tests;

public sealed class ApplicationTemplateProjectsTests
{
    private string _root = null!;

    [SetUp]
    public void SetUp()
    {
        _root = Path.Combine(TestContext.CurrentContext.WorkDirectory, "template-mapping-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(_root, "desktop"));
        File.WriteAllText(Path.Combine(_root, "desktop", "game.csproj"), "<Project />");
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_root, recursive: true);

    [Test]
    public void ResolvesPlatformFromCopiedTemplate()
    {
        WriteMapping("{\"schemaVersion\":1,\"projects\":{\"win-x64\":\"desktop/game.csproj\"}}");
        Assert.That(ApplicationTemplateProjects.Resolve(_root, "win-x64"), Is.EqualTo(Path.Combine(_root, "desktop", "game.csproj")));
    }

    [TestCase("{\"schemaVersion\":1,\"projects\":{\"win-x64\":\"../game.csproj\"}}", "win-x64")]
    [TestCase("{\"schemaVersion\":1,\"projects\":{\"win-x64\":\"desktop/game.csproj\"}}", "linux-x64")]
    [TestCase("{\"schemaVersion\":1,\"projects\":{\"win-x64\":\"desktop/game.csproj\",\"win-x64\":\"desktop/game.csproj\"}}", "win-x64")]
    [TestCase("{\"schemaVersion\":1,\"projects\":{\"win-x64\":\"desktop/missing.csproj\"}}", "win-x64")]
    [TestCase("{\"schemaVersion\":2,\"projects\":{\"win-x64\":\"desktop/game.csproj\"}}", "win-x64")]
    public void RejectsInvalidMappings(string json, string runtime)
    {
        WriteMapping(json);
        Assert.Throws<InvalidDataException>(() => ApplicationTemplateProjects.Resolve(_root, runtime));
    }

    private void WriteMapping(string json) => File.WriteAllText(Path.Combine(_root, "app-projects.json"), json);
}
