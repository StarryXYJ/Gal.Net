using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GalNet.Editor.Services;
using GalNet.Media.LibVlc;

namespace GeneralTest.Editor;

public sealed class EditorVlcManagerTests
{
    private string _work = null!;
    private bool _retainWork;

    [SetUp]
    public void SetUp()
    {
        _retainWork = false;
        var repo = new DirectoryInfo(AppContext.BaseDirectory);
        while (repo is not null && !File.Exists(Path.Combine(repo.FullName, "GalNet.slnx"))) repo = repo.Parent;
        Assert.That(repo, Is.Not.Null);
        _work = Path.Combine(repo!.FullName, "output", "vlc-manager-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_work);
    }

    [TearDown]
    public void TearDown()
    {
        if (_retainWork) TestContext.Progress.WriteLine("VLC test files: " + _work);
        else Directory.Delete(_work, recursive: true);
    }

    [Test]
    public async Task DownloadVerifiesAndInstallsBeforeEnabling()
    {
        var package = Package(false);
        using var http = new HttpClient(new FakeHandler(package));
        var manager = Manager(package, http);
        Assert.That(manager.Supported, Is.True);
        Assert.That(manager.Available, Is.False);
        Assert.Throws<InvalidOperationException>(() => manager.SetEnabled(true));
        await manager.DownloadAsync();
        Assert.That(manager.Available, Is.True);
        Assert.That(manager.Enabled, Is.False);
        manager.SetEnabled(true);
        Assert.That(manager.Enabled, Is.True);
        manager.SetEnabled(false);
        Assert.That(manager.Enabled, Is.False);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void RejectsChangedOrUnsafeDownloadWithoutInstalling(bool traversal)
    {
        var expected = Package(false);
        var received = traversal ? Package(true) : Encoding.UTF8.GetBytes("changed");
        using var http = new HttpClient(new FakeHandler(received));
        var manager = Manager(traversal ? received : expected, http);
        Assert.ThrowsAsync<InvalidDataException>(async () => await manager.DownloadAsync());
        Assert.That(manager.Available, Is.False);
        Assert.That(File.Exists(Path.Combine(_work, "escape")), Is.False);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task LinuxAliasesAreRestoredAndUnsafePathsRejected(bool unsafeAlias)
    {
        if (!OperatingSystem.IsLinux()) Assert.Ignore("Linux VLC aliases are only installed on Linux.");
        var package = Package(false, unsafeAlias ? "native/../escape.so" : "native/libvlc.so.5.0");
        using var http = new HttpClient(new FakeHandler(package));
        var manager = Manager(package, http);
        if (unsafeAlias)
        {
            Assert.ThrowsAsync<InvalidDataException>(async () => await manager.DownloadAsync());
            Assert.That(manager.Available, Is.False);
            return;
        }
        await manager.DownloadAsync();
        var native = Path.Combine(_work, "GalNet", "vlc", "1.2.3-preview.1", "linux-x64", "full", "native");
        Assert.That(manager.Available, Is.True);
        Assert.That(File.ReadAllBytes(Path.Combine(native, "libvlc.so.5.0")), Is.EqualTo(File.ReadAllBytes(Path.Combine(native, "libvlc.so.5"))));
    }

    [Test, Explicit("Requires GALNET_VLC_DEDUP_FIXTURE and GALNET_VLC_ORIGINAL_FIXTURE on Linux.")]
    public async Task RealLinuxDeduplicatedPackageRestoresEveryOriginalFile()
    {
        if (!OperatingSystem.IsLinux()) Assert.Ignore("Linux fixture required.");
        _retainWork = true;
        var package = await File.ReadAllBytesAsync(Environment.GetEnvironmentVariable("GALNET_VLC_DEDUP_FIXTURE")!);
        using var http = new HttpClient(new FakeHandler(package));
        var manager = Manager(package, http);
        await manager.DownloadAsync();
        Assert.That(manager.Available, Is.True);
        var full = Path.Combine(_work, "GalNet", "vlc", "1.2.3-preview.1", "linux-x64", "full");
        using var original = ZipFile.OpenRead(Environment.GetEnvironmentVariable("GALNET_VLC_ORIGINAL_FIXTURE")!);
        foreach (var entry in original.Entries)
        {
            using var expected = entry.Open();
            using var actual = File.OpenRead(Path.Combine(full, entry.FullName));
            Assert.That(SHA256.HashData(actual), Is.EqualTo(SHA256.HashData(expected)), entry.FullName);
        }
    }

    [Test, Explicit("Requires GALNET_VLC_FULL_FIXTURE and loads a real Windows VLC payload.")]
    public async Task RealFullPackageCanBeDownloadedAndLoaded()
    {
        _retainWork = true; // Windows retains the loaded native DLL until the test host exits.
        var path = Environment.GetEnvironmentVariable("GALNET_VLC_FULL_FIXTURE") ?? throw new InvalidOperationException("Missing fixture.");
        var package = await File.ReadAllBytesAsync(path);
        using var http = new HttpClient(new FakeHandler(package));
        var manager = Manager(package, http);
        await manager.DownloadAsync();
        manager.SetEnabled(true);
        using var instance = manager.CreateFactory().Create("--no-audio", "--no-video");
        Assert.That(instance.Version, Does.StartWith("3."));
    }

    [Test, Explicit("Requires GALNET_VLC_EXTENDED_FIXTURE and loads a real Windows VLC payload.")]
    public void RealExtendedPackageCanBeLoaded()
    {
        var native = Environment.GetEnvironmentVariable("GALNET_VLC_EXTENDED_FIXTURE") ?? throw new InvalidOperationException("Missing fixture.");
        var factory = new LibVlcFactory(new() { NativeLibraryDirectory = native, PluginDirectory = Path.Combine(native, "plugins") });
        using var instance = factory.Create("--no-audio", "--no-video");
        Assert.That(instance.Version, Does.StartWith("3."));
    }

    private EditorVlcManager Manager(byte[] package, HttpClient http)
    {
        const string version = "1.2.3-preview.1";
        var rid = OperatingSystem.IsWindows() ? "win-x64" : "linux-x64";
        var metadata = Path.Combine(_work, "release.json");
        File.WriteAllText(metadata, JsonSerializer.Serialize(new { version, runtime = rid,
            asset = $"GalNet-VLC-Full-{version}-{rid}.zip", sha256 = Convert.ToHexStringLower(SHA256.HashData(package)) }));
        return new EditorVlcManager(metadata, _work, http);
    }

    private static byte[] Package(bool traversal, string? alias = null)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            var names = OperatingSystem.IsWindows()
                ? new[] { "native/libvlc.dll", "native/libvlccore.dll", "native/plugins/test.dll" }
                : new[] { "native/libvlc.so.5", "native/libvlccore.so.9", "native/vlc/plugins/test.so" };
            foreach (var name in traversal ? names.Append("../escape") : names)
            {
                using var writer = new StreamWriter(archive.CreateEntry(name).Open());
                writer.Write("payload");
            }
            if (alias is not null)
            {
                using var writer = new StreamWriter(archive.CreateEntry("vlc-aliases.json").Open());
                writer.Write(JsonSerializer.Serialize(new Dictionary<string, string> { [alias] = "native/libvlc.so.5" }));
            }
        }
        return stream.ToArray();
    }

    private sealed class FakeHandler(byte[] data) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(data) });
    }
}
