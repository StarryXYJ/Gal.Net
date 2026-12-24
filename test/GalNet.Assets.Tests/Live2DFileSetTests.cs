using System.Text.Json;
using GalNet.Assets.Provider;
using GalNet.Contracts.Builtins.Assets;
using GalNet.Core.Assets;

namespace GalNet.Assets.Tests;

public sealed class Live2DFileSetTests
{
    private static readonly IResourceTypeCatalog Types = BuiltinResourceTypes.CreateCatalog();
    private string _root = null!;
    private string Assets => Path.Combine(_root, "Assets");

    [SetUp]
    public void SetUp()
    {
        var output = Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../../../output"));
        _root = Path.Combine(output, "live2d-fileset-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Assets);
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    [Test]
    public void Resource_type_uses_the_longest_registered_suffix()
    {
        Assert.That(Types.TryGetByPath("Actors/Haru.model3.json", out var model), Is.True);
        Assert.That(model.TypeId, Is.EqualTo("live2d"));
        Assert.That(Types.TryGetByPath("Actors/idle.motion3.json", out var motion), Is.True);
        Assert.That(motion.TypeId, Is.EqualTo("live2d-data"));
        Assert.That(Types.TryGetByPath("Actors/body.PNG", out var sprite), Is.True);
        Assert.That(sprite.TypeId, Is.EqualTo("sprite"));
    }

    [Test]
    public async Task Pak_reconstructs_paths_and_shared_leases_without_source_files()
    {
        Fixture();
        using (var provider = new LocalFileProvider(Assets, Types))
        using (var archive = await provider.OpenArchiveAsync("assets"))
        {
            var available = archive.AssetIds.Select(id => archive.GetAsset(id)!).ToArray();
            var closure = AssetDependencyCollector.Collect(available, ["model"], Types);
            Assert.That(closure.Complete, Is.True);
            Assert.That(closure.Files.Select(file => file.Id), Is.EquivalentTo(new[] { "model", "moc", "texture", "motion" }));
            File.WriteAllBytes(Path.Combine(_root, "assets.pak"), PakBuilder.Build("assets", closure.Files, Types));
        }
        Directory.Delete(Assets, recursive: true);
        using var manager = new AssetManager([new PakFileProvider(_root, Types)]);
        await using var materializer = new AssetFileSetMaterializer(manager, Path.Combine(_root, "cache"));
        var leases = await Task.WhenAll(materializer.AcquireAsync("model"), materializer.AcquireAsync("MODEL"));
        Assert.That(leases[0].EntryPath, Is.EqualTo(leases[1].EntryPath));
        var directory = Path.GetDirectoryName(leases[0].EntryPath)!;
        Assert.That(File.ReadAllText(Path.Combine(directory, "Haru.moc3")), Is.EqualTo("moc"));
        Assert.That(File.ReadAllText(Path.Combine(directory, "..", "shared", "body.png")), Is.EqualTo("texture"));
        Assert.That(File.ReadAllText(Path.Combine(directory, "motions", "idle.motion3.json")), Is.EqualTo("motion"));
        leases[0].Dispose();
        await materializer.DisposeAsync();
        Assert.That(File.Exists(leases[1].EntryPath), Is.True);
        leases[1].Dispose();
        Assert.That(File.Exists(leases[1].EntryPath), Is.False);
    }

    [Test]
    public async Task New_acquire_after_release_reads_updated_project_files()
    {
        Fixture();
        using var manager = new AssetManager([new LocalFileProvider(Assets, Types)]);
        await using var materializer = new AssetFileSetMaterializer(manager, Path.Combine(_root, "cache"));
        using (var first = await materializer.AcquireAsync("model"))
            Assert.That(File.ReadAllText(Path.Combine(Path.GetDirectoryName(first.EntryPath)!, "Haru.moc3")), Is.EqualTo("moc"));
        File.WriteAllText(Path.Combine(Assets, "models", "Haru", "Haru.moc3"), "updated");
        using var next = await materializer.AcquireAsync("model");
        Assert.That(File.ReadAllText(Path.Combine(Path.GetDirectoryName(next.EntryPath)!, "Haru.moc3")), Is.EqualTo("updated"));
    }

    [TestCase("../../../../outside.png")]
    [TestCase("C:/outside.png")]
    [TestCase("/outside.png")]
    public void Unsafe_or_missing_references_reject_the_archive(string path)
    {
        Fixture(path);
        using var provider = new LocalFileProvider(Assets, Types);
        Assert.ThrowsAsync<GalNet.Assets.Live2D.Live2DResourceException>(() => provider.OpenArchiveAsync("assets"));
    }

    private void Fixture(string texture = "../shared/body.png")
    {
        Asset("models/Haru/Haru.model3.json", "model", "live2d", JsonSerializer.Serialize(new
        {
            Version = 3,
            FileReferences = new { Moc = "Haru.moc3", Textures = new[] { texture }, Motions = new { Idle = new[] { new { File = "motions/idle.motion3.json" } } } }
        }));
        Asset("models/Haru/Haru.moc3", "moc", "live2d-data", "moc");
        Asset("models/shared/body.png", "texture", "sprite", "texture");
        Asset("models/Haru/motions/idle.motion3.json", "motion", "live2d-data", "motion");
    }
    private void Asset(string path, string id, string type, string content)
    {
        var full = Path.Combine(Assets, path.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content);
        File.WriteAllText(full + ".meta", JsonSerializer.Serialize(new { id, type, path }));
    }
}
