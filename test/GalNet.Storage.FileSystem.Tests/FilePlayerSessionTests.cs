using GalNet.Contracts.Builtins.Gallery;
using GalNet.Core.Variable;

namespace GalNet.Storage.FileSystem.Tests;

public sealed class FilePlayerSessionTests
{
    private string _directory = null!;

    [SetUp]
    public void SetUp() => _directory = Directory.CreateTempSubdirectory("galnet-player-session-").FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, recursive: true);

    [Test]
    public async Task SecondWriterIsRejectedUntilTheFirstSessionFlushesAndCloses()
    {
        var token = TestContext.CurrentContext.CancellationToken;
        using (var first = await FilePlayerSession.OpenAsync(_directory, GalleryCatalog.Empty, cancellationToken: token))
        {
            first.Progress.MarkRead("group", "entry");
            Assert.ThrowsAsync<PlayerProfileInUseException>(async () =>
                await FilePlayerSession.OpenAsync(Path.Combine(_directory, "."), GalleryCatalog.Empty, cancellationToken: token));
            using var other = await FilePlayerSession.OpenAsync(Path.Combine(_directory, "other"), GalleryCatalog.Empty, cancellationToken: token);
            await first.SaveAsync(0, new() { NodeId = "group" }, token);
            first.Progress.MarkRead("group", "after-save");
        }

        using var reopened = await FilePlayerSession.OpenAsync(_directory, GalleryCatalog.Empty, cancellationToken: token);
        Assert.That(reopened.Progress.IsRead("group", "entry"), Is.True);
        Assert.That(reopened.Progress.IsRead("group", "after-save"), Is.True);
        Assert.That((await reopened.LoadRequiredAsync(0, token)).NodeId, Is.EqualTo("group"));
    }

    [Test]
    public async Task HostRetainsLeaseAcrossSequentialSessions()
    {
        var token = TestContext.CurrentContext.CancellationToken;
        using var lease = FilePlayerProfile.Acquire(_directory);
        using (await FilePlayerSession.OpenUsingProfileAsync(lease, GalleryCatalog.Empty, cancellationToken: token))
        {
            Assert.ThrowsAsync<PlayerProfileInUseException>(async () =>
                await FilePlayerSession.OpenUsingProfileAsync(lease, GalleryCatalog.Empty, cancellationToken: token));
        }

        Assert.Throws<PlayerProfileInUseException>(() => FilePlayerProfile.Acquire(_directory));
        using var reopened = await FilePlayerSession.OpenUsingProfileAsync(lease, GalleryCatalog.Empty, cancellationToken: token);
        Assert.That(reopened.GalleryDataSource, Is.Not.Null);
    }

    [Test]
    public async Task FailedOpenReleasesTheLease()
    {
        var token = TestContext.CurrentContext.CancellationToken;
        var progressPath = Path.Combine(_directory, "progress.json");
        await File.WriteAllTextAsync(progressPath, "{", token);
        Assert.ThrowsAsync<CorruptReadProgressException>(async () =>
            await FilePlayerSession.OpenAsync(_directory, GalleryCatalog.Empty, cancellationToken: token));

        using var lease = FilePlayerProfile.Acquire(_directory);
        Assert.That(lease.DirectoryPath, Is.EqualTo(_directory));
    }

    [Test]
    public async Task ProgressRecoveryPreservesSavesAndPlayerVariables()
    {
        var token = TestContext.CurrentContext.CancellationToken;
        using (var first = await FilePlayerSession.OpenAsync(_directory, GalleryCatalog.Empty, cancellationToken: token))
        {
            await first.SaveAsync(0, new() { NodeId = "chapter" }, token);
            var language = new Variable { Name = "player.language" };
            language.SetValue("zh-CN");
            await first.Variables.UpdatePlayerVariablesAsync(new Dictionary<string, Variable> { [language.Name] = language }, token);
        }

        const string damaged = "{\"version\":2,\"readEntries\":[";
        var path = Path.Combine(_directory, "progress.json");
        await File.WriteAllTextAsync(path, damaged, token);
        Assert.ThrowsAsync<OperationCanceledException>(async () =>
            await FilePlayerSession.OpenAsync(_directory, GalleryCatalog.Empty, 60, (_, _) => Task.FromResult(false), token));
        Assert.That(await File.ReadAllTextAsync(path, token), Is.EqualTo(damaged));
        Assert.That(Directory.EnumerateFiles(_directory, "progress.json.corrupt-*.bak"), Is.Empty);

        using var recovered = await FilePlayerSession.OpenAsync(_directory, GalleryCatalog.Empty, 60, (error, _) =>
        {
            Assert.That(error.FilePath, Is.EqualTo(path));
            return Task.FromResult(true);
        }, token);
        var backup = Directory.EnumerateFiles(_directory, "progress.json.corrupt-*.bak").Single();
        Assert.That(await File.ReadAllTextAsync(backup, token), Is.EqualTo(damaged));
        Assert.That((await recovered.LoadRequiredAsync(0, token)).NodeId, Is.EqualTo("chapter"));
        Assert.That(recovered.Variables.GetSnapshot(VariableScope.Player)["player.language"].AsString(), Is.EqualTo("zh-CN"));
        recovered.Progress.MarkRead("chapter", "line");
        await recovered.Progress.FlushAsync(token);
        await using var reloadedProgress = new FileGameProgressService(_directory);
        Assert.That(reloadedProgress.IsRead("chapter", "line"), Is.True);
    }
}
