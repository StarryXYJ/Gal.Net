using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using GalNet.Assets;
using GalNet.Contracts.Builtins;
using GalNet.Contracts.Builtins.Assets;
using GalNet.Contracts.Builtins.Gallery;
using GalNet.Core.Entry;
using GalNet.Core.I18n;
using GalNet.Core.Serialization;
using GalNet.Editor.Shared.Services;
using GalNet.GameHost.Content;
using GalNet.Storage.FileSystem;

namespace GalNet.IntegrationTests;

public sealed class PackedDocumentTests
{
    private string _root = null!;
    private string Source => Path.Combine(_root, "source");
    private string Installed => Path.Combine(_root, "pak");
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [SetUp]
    public void Setup()
    {
        _root = Path.Combine(Path.GetTempPath(), "galnet-packed-" + Guid.NewGuid().ToString("N"));
        Put(Source, "Graph/graph.json", """{"version":2,"name":"Packed","rootNodeId":"main","nodes":[{"id":"main","name":"Main","type":"Group","file":"groups/main.rawgalgroup"}],"edges":[],"playerVariables":[],"saveVariables":[]}""");
        Put(Source, "Graph/groups/main.rawgalgroup", """{"version":2,"kind":"Raw","entries":[{"id":"first","type":"dialogue.text","parameters":{"content":"line","speaker":"guide"}}]}""");
        Put(Source, "settings.json", JsonSerializer.Serialize(new DefaultProjectOptions { TargetLocale = I18nLocale.EnUs, AvailableLocales = [I18nLocale.EnUs] }.ToConfiguration()));
        Put(Source, "I18n/catalog/characters.json", """[{"id":"guide","displayNameKey":"character.guide.name"}]""");
        Put(Source, "I18n/en-US/a.json", """{"line":"first","character":{"guide":{"name":"Guide"}},"fallback":"Default","empty":""}""");
        Put(Source, "I18n/en-US/groups/z.json", """{"line":"last"}""");
        Put(Source, "I18n/zh/main.json", """{"line":"父语言"}""");
        Put(Source, "Assets/voice.ogg", "base audio");
        Put(Source, "Assets/voice.en-US.ogg", "localized audio");
        Put(Source, "Assets/voice.ogg.meta", """{"id":"voice-base","type":"audio"}""");
        Put(Source, "Assets/voice.en-US.ogg.meta", """{"id":"voice-en","type":"audio"}""");
        Put(Source, "I18n/catalog/resource-assets.json", """{"version":1,"entries":[{"assetId":"voice-base","baseCulture":"en-US","variants":{"zh-CN":"voice-en"}}]}""");
        Put(Source, "I18n/External/en-US.json", "broken external author file must not enter the package");
        Put(Source, "I18n/en-US/README.txt", "Author notes are not runtime text sources.");
        BuiltinVisualTestAssets.Install(Source);
    }

    [TearDown] public void Cleanup() => Directory.Delete(_root, true);

    private async Task Export()
    {
        var types = BuiltinResourceTypes.CreateCatalog();
        var result = await GamePackageExporter.ExportDirectoryAsync("packed-project", "Packed", Source, Installed, types,
            BuiltinGalleryTypes.CreateCatalog(types), new TargetProfileEntryCatalog(BuiltinSchemas.CreateAllModules()), DefaultProjectConfiguration.Schema);
        Assert.That(result.Success, Is.True, result.Error);
    }

    private async Task<GameContent> Load()
    {
        var types = BuiltinResourceTypes.CreateCatalog();
        return await (await GameInstallation.OpenAsync(Installed)).CreateContentProvider(types, BuiltinGalleryTypes.CreateCatalog(types),
            new() { Configurations = DefaultProjectConfiguration.Schema, SelectDefaultCulture = configuration => configuration.ReadDefaultOptions().TargetLocale.Code }).LoadAsync();
    }

    [Test]
    public async Task SteamAchievementExportChecksDeclaredIdAndPacksConfiguration()
    {
        Put(Source, "Graph/groups/main.rawgalgroup", """{"version":2,"kind":"Raw","entries":[{"id":"achievement","type":"achievement.unlock","parameters":{"id":"FIRST"}}]}""");
        var configuration = new DefaultProjectOptions { TargetLocale = I18nLocale.EnUs, AvailableLocales = [I18nLocale.EnUs] }.ToConfiguration();
        configuration.Set(SteamProjectOptions.Section, new() { Enabled = true, AppId = 12345, Achievements = ["OTHER"] });
        Put(Source, "settings.json", JsonSerializer.Serialize(configuration));
        var types = BuiltinResourceTypes.CreateCatalog();
        var entries = new TargetProfileEntryCatalog(BuiltinSchemas.CreateAllModules());
        var failed = await GamePackageExporter.ExportDirectoryAsync("packed-project", "Packed", Source, Installed, types,
            BuiltinGalleryTypes.CreateCatalog(types), entries, DefaultProjectConfiguration.Schema);
        Assert.That(failed.Success, Is.False);
        Assert.That(failed.Error, Does.Contain("FIRST"));
        Assert.That(Directory.Exists(Installed), Is.False);
        configuration.Set(SteamProjectOptions.Section, new() { Enabled = true, AppId = 12345, Achievements = ["FIRST"] });
        Put(Source, "settings.json", JsonSerializer.Serialize(configuration));
        await Export();
        var loaded = await Load();
        Assert.That(loaded.Configuration.Read(SteamProjectOptions.Section).Achievements, Is.EqualTo(new[] { "FIRST" }));
    }

    [Test]
    public void LegacyInstalledDirectoriesAreRejected()
    {
        Directory.CreateDirectory(Installed);
        File.WriteAllText(Path.Combine(Installed, "content.json"), "{\"version\":2}");
        var types = BuiltinResourceTypes.CreateCatalog();
        Assert.ThrowsAsync<InvalidDataException>(() => GameInstallation.OpenAsync(Installed));
        Assert.Throws<InvalidDataException>(() => InstalledGameDescriptor.Read(Installed));
        Assert.ThrowsAsync<InvalidDataException>(() => new InstalledGameContentProvider(Installed, types, BuiltinGalleryTypes.CreateCatalog(types)).LoadAsync());
        File.Delete(Path.Combine(Installed, "content.json"));
        File.WriteAllText(Path.Combine(Installed, "old.galnet"), "{}");
        Assert.ThrowsAsync<InvalidDataException>(() => GameInstallation.OpenAsync(Installed));
    }

    [Test]
    public async Task BuiltInDocumentsAndLanguagesArePackedWithDeterministicMerging()
    {
        await Export();
        var packed = PackedGameDocuments.ReadGame(File.ReadAllBytes(Path.Combine(Installed, "game.pak")));
        Assert.That(packed.Manifest.Version, Is.EqualTo(3));
        Assert.That(Directory.GetFiles(Installed, "*.json", SearchOption.AllDirectories), Is.Empty);
        Assert.That(Directory.GetFiles(Installed, "*.galnet", SearchOption.AllDirectories), Is.Empty);
        var languages = PackedGameDocuments.Read(File.ReadAllBytes(Path.Combine(Installed, "localization.pak")));
        Assert.That(languages.Documents.Keys, Is.EquivalentTo(new[] { "resource-assets.json", "texts/en-US.json", "texts/zh.json" }));
        Assert.That(ResourceAssetLocalizationCatalog.Parse(languages.GetText("resource-assets.json"))
            .ResolveAssetId("voice-base", "zh-CN", "en-US"), Is.EqualTo("voice-en"));
        var content = await Load();
        Assert.That(content.Localization.Sources, Has.Count.EqualTo(2));
        Assert.That(content.Localization.Characters.GetRequired("guide").DisplayNameKey, Is.EqualTo("character.guide.name"));
        Assert.That(content.Localization.ResourceAssets.ResolveAssetId("voice-base", "zh-CN", "en-US"), Is.EqualTo("voice-en"));
        var culture = CultureInfo.GetCultureInfo("en-US");
        var resolver = content.Localization.CreateResolver(() => culture);
        Assert.That(resolver.Resolve("line"), Is.EqualTo("last"));
        Assert.That(resolver.Resolve("character.guide.name"), Is.EqualTo("Guide"));
        Assert.That(resolver.Resolve("empty"), Is.Empty);
        culture = CultureInfo.GetCultureInfo("zh-CN");
        Assert.That(resolver.Resolve("line"), Is.EqualTo("父语言"));
        Assert.That(resolver.Resolve("fallback"), Is.EqualTo("Default"));
        var moved = Path.Combine(_root, "moved");
        var originalProfile = GalNet.GameApp.SampleCustomization.GetProfileDirectory(Installed);
        Directory.Move(Installed, moved);
        Assert.That(GalNet.GameApp.SampleCustomization.GetProfileDirectory(moved), Is.EqualTo(originalProfile));
        await Export();
        Assert.That(File.ReadAllBytes(Path.Combine(Installed, "game.pak")), Is.EqualTo(File.ReadAllBytes(Path.Combine(moved, "game.pak"))));
        Assert.That(GalNet.GameApp.SampleCustomization.GetProfileDirectory(Installed), Is.EqualTo(GalNet.GameApp.SampleCustomization.GetProfileDirectory(moved)));
    }

    [Test]
    public async Task AuthorJsonWithByteOrderMarksIsNormalizedToPackedUtf8()
    {
        foreach (var relative in new[] { "I18n/catalog/characters.json", "I18n/en-US/a.json" })
        {
            var path = Path.Combine(Source, relative);
            var text = File.ReadAllText(path);
            File.WriteAllText(path, text, relative.EndsWith("a.json", StringComparison.Ordinal) ? new UTF8Encoding(true) : Encoding.Unicode);
        }
        await Export();
        var content = await Load();
        Assert.That(content.Localization.CreateResolver(() => CultureInfo.GetCultureInfo("en-US")).Resolve("character.guide.name"), Is.EqualTo("Guide"));
    }

    [Test]
    public async Task ExternalFilesPartiallyOverrideAddCulturesAndSkipInvalidSources()
    {
        await Export();
        Put(Installed, "I18n/en-US.json", """{"line":"external"}""");
        Put(Installed, "I18n/en-US/z.json", """{"line":"ignored"}""");
        Put(Installed, "I18n/fr-FR.json", """{"line":"Bonjour"}""");
        Put(Installed, "I18n/ja-JP.json", """{"line":"こんにちは"}""");
        Put(Installed, "I18n/de-DE.json", "broken JSON");
        Put(Installed, "I18n/es-ES.json", """{"line":7}""");
        var content = await Load();
        Assert.That(content.Localization.Diagnostics, Has.Count.EqualTo(2));
        Assert.That(content.Localization.Sources, Has.Count.EqualTo(2));
        var culture = CultureInfo.GetCultureInfo("en-US");
        var resolver = content.Localization.CreateResolver(() => culture);
        Assert.That(resolver.Resolve("line"), Is.EqualTo("external"));
        Assert.That(resolver.Resolve("fallback"), Is.EqualTo("Default"));
        culture = CultureInfo.GetCultureInfo("fr-FR");
        Assert.That(resolver.Resolve("line"), Is.EqualTo("Bonjour"));
        Assert.That(resolver.AvailableCultures.Select(item => item.Name), Does.Contain("fr-FR"));
        culture = CultureInfo.GetCultureInfo("ja-JP");
        Assert.That(resolver.Resolve("line"), Is.EqualTo("こんにちは"));
        Assert.That(resolver.Resolve("fallback"), Is.EqualTo("Default"));
        Assert.That(content.Localization.Characters.GetRequired("guide").DisplayNameKey, Is.EqualTo("character.guide.name"));
    }

    [Test]
    public async Task ExternalTextCannotCompleteAnInvalidBuiltInDefaultLanguage()
    {
        await Export();
        var gamePath = Path.Combine(Installed, "game.pak");
        var game = PackedGameDocuments.ReadGame(File.ReadAllBytes(gamePath));
        var languages = PackedGameDocuments.Read(File.ReadAllBytes(Path.Combine(Installed, "localization.pak"))).Documents.ToDictionary();
        var text = JsonSerializer.Deserialize<Dictionary<string, string>>(languages["texts/en-US.json"])!;
        text.Remove("line");
        languages["texts/en-US.json"] = JsonSerializer.SerializeToUtf8Bytes(text);
        var bytes = PackedGameDocuments.Build(game.Manifest.ProjectId, game.Manifest.BuildId, languages);
        File.WriteAllBytes(Path.Combine(Installed, "localization.pak"), bytes);
        var updated = game.Manifest.LocalizationPak! with { Size = bytes.LongLength, Sha256 = CryptoHelper.HashSHA256(bytes) };
        var documents = game.Documents.Documents.ToDictionary();
        documents[GameContentManifest.FileName] = JsonSerializer.SerializeToUtf8Bytes(game.Manifest with { LocalizationPak = updated }, JsonOptions);
        documents[PackedGameDocuments.InstallationPath] = JsonSerializer.SerializeToUtf8Bytes(game.Installation with
        { Files = game.Installation.Files.Select(file => file.Path == "localization.pak" ? updated : file).ToArray() }, JsonOptions);
        File.WriteAllBytes(gamePath, PackedGameDocuments.Build(game.Manifest.ProjectId, game.Manifest.BuildId, documents));
        Put(Installed, "I18n/en-US.json", """{"line":"external cannot repair built-in content"}""");
        var error = Assert.ThrowsAsync<InvalidDataException>(async () => await Load());
        Assert.That(error!.Message, Does.Contain("missing required localization key 'line'"));
    }

    [TestCase("game.pak")]
    [TestCase("localization.pak")]
    public async Task CorruptedPackedDocumentsAreRejectedWithoutLegacyFallback(string file)
    {
        await Export();
        var path = Path.Combine(Installed, file);
        var bytes = File.ReadAllBytes(path);
        bytes[^1] ^= 1;
        File.WriteAllBytes(path, bytes);
        Put(Installed, "settings.json", "{}");
        Assert.DoesNotThrow(() => GalNet.GameApp.SampleCustomization.GetProfileDirectory(Installed));
        Assert.ThrowsAsync<InvalidDataException>(async () => await Load());
    }

    [TestCase("identity")]
    [TestCase("index")]
    [TestCase("extra")]
    [TestCase("old-version")]
    public async Task InternalDescriptorAndInstallationIndexMustAgree(string change)
    {
        await Export();
        var original = PackedGameDocuments.ReadGame(File.ReadAllBytes(Path.Combine(Installed, "game.pak")));
        var documents = original.Documents.Documents.ToDictionary();
        if (change == "old-version")
            documents[PackedGameDocuments.InstallationPath] = JsonSerializer.SerializeToUtf8Bytes(original.Installation with { Version = 3 }, JsonOptions);
        else if (change == "index")
            documents[PackedGameDocuments.InstallationPath] = JsonSerializer.SerializeToUtf8Bytes(original.Installation with { Files = [] }, JsonOptions);
        else if (change == "extra") documents["unexpected.json"] = "{}"u8.ToArray();
        var bytes = PackedGameDocuments.Build(change == "identity" ? "another-project" : original.Manifest.ProjectId, original.Manifest.BuildId, documents);
        Assert.Throws<InvalidDataException>(() => PackedGameDocuments.ReadGame(bytes));
    }

    [Test]
    public async Task ArchiveInstallationPreservesEmptyDirectoriesAndExistingExternalTranslation()
    {
        var types = BuiltinResourceTypes.CreateCatalog();
        var result = await GamePackageExporter.ExportAsync("packed-project", "Packed", Source, Path.Combine(_root, "packages"), types,
            BuiltinGalleryTypes.CreateCatalog(types), new TargetProfileEntryCatalog(BuiltinSchemas.CreateAllModules()), DefaultProjectConfiguration.Schema);
        Assert.That(result.Success, Is.True, result.Error);
        var installed = await GalpakInstaller.InstallAsync(result.PackagePath!);
        var descriptor = InstalledGameDescriptor.Read(installed);
        foreach (var directory in PackedGameDocuments.ExtensionDirectories(descriptor.BuildId))
            Assert.That(Directory.Exists(Path.Combine(installed, directory)), Is.True, directory);
        var extracted = Path.Combine(_root, "extracted");
        ZipFile.ExtractToDirectory(result.PackagePath!, extracted);
        foreach (var directory in PackedGameDocuments.ExtensionDirectories(descriptor.BuildId))
            Assert.That(Directory.Exists(Path.Combine(extracted, "pak", directory)), Is.True, directory);
        Put(installed, "I18n/en-US.json", """{"line":"preserved"}""");
        Assert.That(await GalpakInstaller.InstallAsync(result.PackagePath!), Is.EqualTo(installed));
        Assert.That(File.ReadAllText(Path.Combine(installed, "I18n/en-US.json")), Does.Contain("preserved"));
        var installedGame = Path.Combine(installed, "game.pak");
        var originalGame = File.ReadAllBytes(installedGame);
        var damagedGame = originalGame.ToArray();
        damagedGame[^1] ^= 1;
        File.WriteAllBytes(installedGame, damagedGame);
        Assert.ThrowsAsync<InvalidOperationException>(() => GalpakInstaller.InstallAsync(result.PackagePath!));
        Assert.That(File.ReadAllBytes(installedGame), Is.EqualTo(damagedGame));
        File.WriteAllBytes(installedGame, originalGame);
        using (var zip = ZipFile.Open(result.PackagePath!, ZipArchiveMode.Update))
        {
            var entry = zip.GetEntry("pak/localization.pak")!;
            using var stream = entry.Open();
            stream.Position = stream.Length - 1;
            var previous = stream.ReadByte();
            stream.Position--;
            stream.WriteByte((byte)(previous ^ 1));
        }
        Assert.ThrowsAsync<InvalidDataException>(() => GalpakInstaller.InstallAsync(result.PackagePath!, installed));
        Assert.That(File.ReadAllBytes(installedGame), Is.EqualTo(originalGame));
        Assert.ThrowsAsync<InvalidDataException>(() => GalpakInstaller.InstallAsync(result.PackagePath!, Path.Combine(_root, "broken")));
        Assert.That(Directory.Exists(Path.Combine(_root, "broken")), Is.False);
    }

    private static void Put(string root, string path, string text)
    {
        var destination = Path.Combine(root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        File.WriteAllText(destination, text);
    }
}
