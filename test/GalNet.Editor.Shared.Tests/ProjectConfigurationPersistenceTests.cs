using System.Text.Json;
using GalNet.Contracts.Builtins;
using GalNet.Core.Configuration;
using GalNet.Core.Entry;
using GalNet.Editor.Abstraction.Commands;
using GalNet.Editor.Shared.Commands;
using GalNet.Editor.Shared.Services;

namespace GeneralTest.Editor;

public sealed class ProjectConfigurationPersistenceTests
{
    private string _root = null!;

    [SetUp]
    public async Task SetUp()
    {
        _root = Path.Combine(Path.GetTempPath(), "GalNet-config-" + Guid.NewGuid().ToString("N"));
        await EditorProjectCreator.CreateAsync(new(_root, "Configuration"));
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_root, true);

    [Test]
    public async Task DefaultEditorPatchKeepsUnownedConfigurationAndRejectsPartialUpdates()
    {
        var persistence = Persistence();
        var document = persistence.Load();
        document.Configuration.SetRaw("developer.options", new(4, JsonSerializer.SerializeToElement(new { enabled = true })));
        document.Configuration.SetRaw(DefaultProjectConfiguration.Section.Id, new(DefaultProjectConfiguration.Section.Version,
            JsonSerializer.SerializeToElement(new { defaultWidth = 1280, future = new { enabled = true } })));
        var handler = new BuiltInEditorCommandHandler(new TargetProfileEntryCatalog(BuiltinSchemas.CreateAllModules()), DefaultProjectConfiguration.Schema);
        var result = handler.Execute(document, new PatchConfigurationCommand(DefaultProjectConfiguration.Section.Id, new Dictionary<string, JsonElement>
        { ["defaultWidth"] = JsonSerializer.SerializeToElement(1440), ["unknown"] = JsonSerializer.SerializeToElement(1) }), new(0, false));
        Assert.That(result.Success, Is.False);
        Assert.That(document.Configuration.ReadDefaultOptions().DefaultWidth, Is.EqualTo(1280));
        result = handler.Execute(document, new PatchConfigurationCommand(DefaultProjectConfiguration.Section.Id, new Dictionary<string, JsonElement>
        { ["defaultWidth"] = JsonSerializer.SerializeToElement(1440) }), new(0, false));
        Assert.That(result.Success, Is.True);
        await persistence.SaveAsync(document);
        var restored = Persistence().Load().Configuration;
        Assert.That(restored.ReadDefaultOptions().DefaultWidth, Is.EqualTo(1440));
        Assert.That(restored.Sections["developer.options"].Version, Is.EqualTo(4));
        Assert.That(restored.Sections["developer.options"].Data.GetProperty("enabled").GetBoolean(), Is.True);
        Assert.That(restored.Sections[DefaultProjectConfiguration.Section.Id].Data.GetProperty("future").GetProperty("enabled").GetBoolean(), Is.True);
    }

    [Test]
    public void InvalidKnownSectionCannotBePublishedOrLoadedWhenSchemaIsSelected()
    {
        var persistence = Persistence();
        var document = persistence.Load();
        var path = Path.Combine(_root, "settings.json");
        var original = File.ReadAllBytes(path);
        document.Configuration.SetRaw(DefaultProjectConfiguration.Section.Id, new(DefaultProjectConfiguration.Section.Version, JsonSerializer.SerializeToElement(new { defaultWidth = 0 })));
        Assert.That(() => persistence.PrepareSave(document), Throws.TypeOf<InvalidDataException>());
        Assert.That(File.ReadAllBytes(path), Is.EqualTo(original));
        File.WriteAllText(path, JsonSerializer.Serialize(document.Configuration));
        Assert.That(() => Persistence().Load(), Throws.TypeOf<InvalidDataException>());
    }

    [Test]
    public async Task SteamOptionsDefaultToDisabledAndRoundTripWithoutDiscardingUnknownFields()
    {
        var persistence = Persistence();
        var document = persistence.Load();
        var configuration = document.Configuration;
        Assert.That(configuration.Read(SteamProjectOptions.Section).Enabled, Is.False);
        Assert.That(configuration.Sections.ContainsKey(SteamProjectOptions.Section.Id), Is.False);
        configuration.SetRaw(SteamProjectOptions.Section.Id, new(1,
            JsonSerializer.SerializeToElement(new { enabled = false, future = "preserved" })));
        configuration.Set(SteamProjectOptions.Section, new SteamProjectOptions
        {
            Enabled = true, AppId = 12345, Achievements = ["CHAPTER_1", "chapter_1"]
        });
        await persistence.SaveAsync(document);
        var restored = Persistence().Load().Configuration;
        var steam = restored.Read(SteamProjectOptions.Section);
        Assert.That(steam.Enabled, Is.True);
        Assert.That(steam.AppId, Is.EqualTo(12345));
        Assert.That(steam.Achievements, Is.EqualTo(new[] { "CHAPTER_1", "chapter_1" }));
        Assert.That(restored.Sections[SteamProjectOptions.Section.Id].Data.GetProperty("future").GetString(), Is.EqualTo("preserved"));
    }

    [Test]
    public void SteamOptionsRejectInvalidIdsAndDoNotReplaceSavedValues()
    {
        var configuration = new ProjectConfiguration();
        configuration.Set(SteamProjectOptions.Section, new SteamProjectOptions { AppId = 42 });
        foreach (var invalid in new[]
        {
            new SteamProjectOptions { Enabled = true },
            new SteamProjectOptions { AppId = -1 },
            new SteamProjectOptions { AppId = (long)uint.MaxValue + 1 },
            new SteamProjectOptions { Achievements = [" "] },
            new SteamProjectOptions { Achievements = ["ONE", "ONE"] }
        })
        {
            Assert.That(() => configuration.Set(SteamProjectOptions.Section, invalid), Throws.TypeOf<InvalidDataException>());
            Assert.That(configuration.Read(SteamProjectOptions.Section).AppId, Is.EqualTo(42));
        }
    }

    private DirectProjectPersistence Persistence() => new(_root,
        new EditorDocumentRepository(new TargetProfileEntryCatalog(BuiltinSchemas.CreateAllModules())), DefaultProjectConfiguration.Schema);
}
