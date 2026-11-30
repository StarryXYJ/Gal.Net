using GalNet.Contracts.Builtins.Gallery;
using GalNet.GameHost;
using GalNet.GameHost.Gallery;
using GalNet.Runtime.Variables;

namespace GalNet.Storage.FileSystem;

/// <summary>Default file-system composition of player persistence.</summary>
public static class FilePlayerSession
{
    public static Task<PlayerSession> OpenAsync(string profileDirectory, GalleryCatalog gallery,
        int maxSlots = 60, CancellationToken cancellationToken = default) =>
        OpenAsync(profileDirectory, gallery, maxSlots, null, cancellationToken);

    public static async Task<PlayerSession> OpenAsync(string profileDirectory, GalleryCatalog gallery,
        int maxSlots, Func<CorruptReadProgressException, CancellationToken, Task<bool>>? confirmProgressRecovery,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var profile = FilePlayerProfile.Acquire(profileDirectory);
        return await OpenUsingProfileAsync(profile, gallery, maxSlots, confirmProgressRecovery, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Opens storage under a lease already held by the host.</summary>
    public static Task<PlayerSession> OpenUsingProfileAsync(FilePlayerProfile profile, GalleryCatalog gallery,
        int maxSlots = 60, CancellationToken cancellationToken = default) =>
        OpenUsingProfileAsync(profile, gallery, maxSlots, null, cancellationToken);

    public static async Task<PlayerSession> OpenUsingProfileAsync(FilePlayerProfile profile, GalleryCatalog gallery,
        int maxSlots, Func<CorruptReadProgressException, CancellationToken, Task<bool>>? confirmProgressRecovery,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        profile.BeginSession();
        var saves = new FileSaveService(profile.DirectoryPath, maxSlots);
        PlayerVariableService? variables = null;
        FileGameProgressService? progress = null;
        try
        {
            var store = new FilePlayerVariableStore(profile.DirectoryPath);
            try { variables = await PlayerVariableService.CreateAsync(store, cancellationToken); }
            catch { store.Dispose(); throw; }
            variables.ConfigureSystemVariables(GalleryUnlockVariable.CreateDefinitions(gallery));
            try { progress = new FileGameProgressService(profile.DirectoryPath); }
            catch (CorruptReadProgressException error) when (confirmProgressRecovery is not null)
            {
                if (!await confirmProgressRecovery(error, cancellationToken).ConfigureAwait(false))
                    throw new OperationCanceledException("Read progress recovery was declined.", cancellationToken);
                var backup = error.FilePath + ".corrupt-" + Guid.NewGuid().ToString("N") + ".bak";
                await FilePublication.MoveFileAsync(error.FilePath, backup, cancellationToken: cancellationToken).ConfigureAwait(false);
                progress = new FileGameProgressService(profile.DirectoryPath);
            }
            var ownedProgress = progress;
            return new PlayerSession(saves, variables, progress, new GalleryDataSource(gallery, variables), async token =>
            {
                await saves.ClearAsync(token);
                ownedProgress.Clear();
            }, profile.EndSession);
        }
        catch (Exception error)
        {
            var cleanup = new ResourceCleanup();
            cleanup.Run(() => progress?.Dispose());
            cleanup.Run(() => variables?.Dispose());
            cleanup.Run(saves.Dispose);
            cleanup.Run(profile.EndSession);
            cleanup.ThrowIfFailed(error);
            throw;
        }
    }
}
