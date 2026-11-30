using GalNet.Contracts.Builtins.Gallery;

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
        Assert.CatchAsync<System.Text.Json.JsonException>(async () =>
            await FilePlayerSession.OpenAsync(_directory, GalleryCatalog.Empty, cancellationToken: token));

        using var lease = FilePlayerProfile.Acquire(_directory);
        Assert.That(lease.DirectoryPath, Is.EqualTo(_directory));
    }
}
