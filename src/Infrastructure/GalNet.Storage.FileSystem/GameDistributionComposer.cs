using System.IO.Compression;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using GalNet.Assets;
using GalNet.Core.Assets;
using GalNet.Core.Serialization;

namespace GalNet.Storage.FileSystem;

public sealed record GameDistributionResult(string PackagePath, string Sha256, string ProjectId, string BuildId);

/// <summary>Combines immutable application and content inputs without invoking a compiler or loading project code.</summary>
public static partial class GameDistributionComposer
{
    public const string ManifestPath = "docs/release-manifest.json";
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        AllowDuplicateProperties = false,
        WriteIndented = true
    };

    public static async Task<GameDistributionResult> ComposeAsync(string runtime, string content, string output,
        CancellationToken cancellationToken = default)
    {
        var runtimeSource = Path.GetFullPath(runtime);
        var contentSource = Path.GetFullPath(content);
        var target = Path.GetFullPath(output);
        if (!target.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) && !IsTarGz(target))
            throw new ArgumentException("Distribution output must be a new .zip (Windows) or .tar.gz (Linux) file.", nameof(output));
        foreach (var input in new[] { runtimeSource, contentSource })
        {
            FileSystemPaths.RequireNoLinks(input, "Distribution inputs cannot use symbolic links.");
            if (FileSystemPaths.IsSameOrChild(target, input)) throw new InvalidDataException("Output must be outside the input paths.");
        }
        FileSystemPaths.RequireNoLinks(target, "Distribution output cannot use symbolic links.");
        if (File.Exists(target) || Directory.Exists(target)) throw new IOException("Distribution output already exists.");
        var parent = Path.GetDirectoryName(target)!;
        Directory.CreateDirectory(parent);
        var stage = Path.Combine(parent, ".compose-" + Guid.NewGuid().ToString("N"));
        var temporary = target + ".compose-" + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            var game = Path.Combine(stage, "game");
            Dictionary<string, UnixFileMode>? unixModes = null;
            if (Directory.Exists(runtimeSource)) await CopyTreeAsync(runtimeSource, game, cancellationToken);
            else if (IsTarGz(runtimeSource))
            {
                unixModes = await ExtractTarRuntimeAsync(runtimeSource, game, cancellationToken);
                if (!File.Exists(Path.Combine(game, ApplicationPackageLayout.FileName)))
                {
                    var children = Directory.GetFileSystemEntries(game);
                    if (children.Length != 1 || !Directory.Exists(children[0]))
                        throw new InvalidDataException("Runtime archive must contain one application root.");
                    game = children[0];
                    var prefix = Path.GetFileName(game) + "/";
                    unixModes = unixModes.Where(pair => pair.Key.StartsWith(prefix, StringComparison.Ordinal))
                        .ToDictionary(pair => pair.Key[prefix.Length..], pair => pair.Value, StringComparer.OrdinalIgnoreCase);
                }
            }
            else await ExtractRuntimeAsync(runtimeSource, game, cancellationToken);
            var layout = ApplicationPackageLayout.Read(game);
            var manifest = await VerifyApplicationAsync(game, layout, cancellationToken);
            if (layout.RuntimeIdentifier is not ("win-x64" or "linux-x64"))
                throw new InvalidDataException("compose currently supports win-x64 and linux-x64 distributions.");
            var linux = layout.RuntimeIdentifier == "linux-x64";
            if (linux != IsTarGz(target))
                throw new InvalidDataException("Use .zip output for Windows and .tar.gz output for Linux.");
            if (manifest["package"]?.GetValue<string>() != "Sample")
                throw new InvalidDataException("Select a pure Sample runtime package without installed game content.");
            if (linux)
            {
                if (unixModes is null)
                {
                    if (!Directory.Exists(runtimeSource) || OperatingSystem.IsWindows())
                        throw new InvalidDataException("Linux directory permissions require a Unix host; use a .tar.gz runtime on Windows.");
                    unixModes = CaptureUnixModes(runtimeSource);
                }
                VerifyLinuxEntry(game, layout, manifest, unixModes);
            }
            else
            {
                using var stream = File.OpenRead(FileSystemPaths.ResolveRelativeFile(game, layout.EntryPoint));
                using var pe = new PEReader(stream);
                if (pe.PEHeaders.CoffHeader.Machine != Machine.Amd64 || pe.PEHeaders.CorHeader is not null)
                    throw new InvalidDataException("The win-x64 application entry must be an x64 native apphost.");
            }
            var gameContent = FileSystemPaths.ResolveRelativeFile(game, layout.ContentDirectory);
            if (Directory.Exists(gameContent) && Files(gameContent).Any())
                throw new InvalidDataException("The runtime already contains game content.");

            var preparedContent = Path.Combine(stage, "content");
            var packed = await PrepareContentAsync(contentSource, preparedContent, cancellationToken);
            VerifyContracts(game, layout, packed.Manifest);
            var videoProfile = ReadVideoProfile(packed);
            if (videoProfile != "full")
            {
                await VerifyVideosAsync(preparedContent, packed, videoProfile, stage, cancellationToken);
                if (linux)
                {
                    var media = FileSystemPaths.ResolveRelativeFile(game, layout.ManagedDirectory + "/native");
                    var bundle = Path.Combine(media, "vlc-bundle");
                    if (File.Exists(Path.Combine(game, "docs/vlc-bundle.json")))
                    {
                        try
                        {
                            using var bundleMetadata = JsonDocument.Parse(await File.ReadAllBytesAsync(Path.Combine(game, "docs/vlc-bundle.json"), cancellationToken));
                            if (!bundleMetadata.RootElement.TryGetProperty("schemaVersion", out var version) || version.GetInt32() != 1)
                                throw new InvalidDataException("Unknown Linux VLC bundle schema.");
                        }
                        catch (Exception error) when (error is JsonException or InvalidOperationException or FormatException)
                        {
                            throw new InvalidDataException("Invalid Linux VLC bundle metadata.", error);
                        }
                        if (!Directory.Exists(bundle)) throw new InvalidDataException("The declared Linux VLC bundle is missing.");
                        Directory.Delete(bundle, recursive: true);
                        if (videoProfile != "none") await InstallVideoProfileAsync(game, layout, videoProfile, bundle, cancellationToken);
                    }
                    else
                    {
                        if (Directory.Exists(media))
                        {
                            var plugins = Path.Combine(media, "vlc");
                            if (Directory.Exists(plugins)) Directory.Delete(plugins, recursive: true);
                            foreach (var file in Directory.EnumerateFiles(media))
                            {
                                var name = Path.GetFileName(file);
                                if (name is "libvlc.so" or "libvlccore.so" || name.StartsWith("libvlc.so.", StringComparison.Ordinal)
                                    || name.StartsWith("libvlccore.so.", StringComparison.Ordinal)) File.Delete(file);
                            }
                        }
                        if (videoProfile != "none") await InstallVideoProfileAsync(game, layout, videoProfile, media, cancellationToken);
                    }
                }
                else
                {
                    var nativeVideo = FileSystemPaths.ResolveRelativeFile(game, layout.ManagedDirectory + "/libvlc");
                    if (Directory.Exists(nativeVideo)) Directory.Delete(nativeVideo, recursive: true);
                    if (videoProfile != "none") await InstallVideoProfileAsync(game, layout, videoProfile, nativeVideo, cancellationToken);
                }
            }
            var unusedProfiles = FileSystemPaths.ResolveRelativeFile(game, layout.ManagedDirectory + "/video-profiles");
            if (Directory.Exists(unusedProfiles)) Directory.Delete(unusedProfiles, recursive: true);
            if (videoProfile is "none" or "full")
            {
                var unusedNotices = FileSystemPaths.ResolveRelativeFile(game, layout.ManagedDirectory + "/video-profile-notices");
                if (Directory.Exists(unusedNotices)) Directory.Delete(unusedNotices, recursive: true);
            }
            await CopyTreeAsync(preparedContent, gameContent, cancellationToken);
            manifest["package"] = "Sample-Game";
            manifest["content"] = new JsonObject { ["projectId"] = packed.Manifest.ProjectId, ["buildId"] = packed.Manifest.BuildId };
            manifest["files"] = JsonSerializer.SerializeToNode(await CaptureFilesAsync(game, cancellationToken), Options);
            await File.WriteAllTextAsync(Path.Combine(game, ManifestPath), manifest.ToJsonString(Options), cancellationToken);
            await VerifyApplicationAsync(game, layout, cancellationToken);
            if (linux) await WriteTarAsync(game, temporary, Path.GetFileName(target)[..^7], unixModes!, cancellationToken);
            else await WriteZipAsync(game, temporary, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            await using var archive = File.OpenRead(temporary);
            var hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(archive, cancellationToken));
            await archive.DisposeAsync();
            await FilePublication.MoveFileAsync(temporary, target, cancellationToken: cancellationToken).ConfigureAwait(false);
            return new(target, hash, packed.Manifest.ProjectId, packed.Manifest.BuildId);
        }
        finally
        {
            if (Directory.Exists(stage)) Directory.Delete(stage, recursive: true);
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    /// <summary>Checks the selected video profile against verified exported content without loading project code.</summary>
    public static async Task<string> VerifyContentVideoProfileAsync(string content, string workingDirectory,
        CancellationToken cancellationToken = default)
    {
        var source = Path.GetFullPath(content);
        var work = Path.GetFullPath(workingDirectory);
        FileSystemPaths.RequireNoLinks(source, "Content cannot use symbolic links.");
        FileSystemPaths.RequireNoLinks(work, "Video inspection workspace cannot use symbolic links.");
        if (Directory.Exists(source) && FileSystemPaths.IsSameOrChild(work, source))
            throw new InvalidDataException("Video inspection workspace must be outside the content directory.");
        Directory.CreateDirectory(work);
        var stage = Path.Combine(work, ".video-check-" + Guid.NewGuid().ToString("N"));
        try
        {
            var prepared = Path.Combine(stage, "content");
            var packed = await PrepareContentAsync(source, prepared, cancellationToken);
            var profile = ReadVideoProfile(packed);
            if (profile != "full") await VerifyVideosAsync(prepared, packed, profile, stage, cancellationToken);
            return profile;
        }
        finally { if (Directory.Exists(stage)) Directory.Delete(stage, recursive: true); }
    }

    private static async Task<PackedGamePackage> PrepareContentAsync(string source, string destination, CancellationToken ct)
    {
        if (Directory.Exists(source)) await CopyTreeAsync(source, destination, ct);
        else await GalpakInstaller.InstallAsync(source, destination, ct);
        var packed = PackedGameDocuments.ReadGame(await File.ReadAllBytesAsync(Path.Combine(destination, PackedGameDocuments.GameFileName), ct));
        await VerifyContentAsync(destination, packed, ct);
        return packed;
    }

    private static string ReadVideoProfile(PackedGamePackage packed)
    {
        using var settings = JsonDocument.Parse(packed.Documents.GetText("settings.json"));
        return settings.RootElement.ValueKind == JsonValueKind.Object && settings.RootElement.TryGetProperty("sections", out _)
            ? (JsonSerializer.Deserialize<GalNet.Core.Configuration.ProjectConfiguration>(settings.RootElement, Options)
                ?? throw new InvalidDataException("Invalid project configuration in the game content."))
                .Read(GalNet.Core.Configuration.ContentPackagingOptions.Section).VideoProfile
            : "full";
    }

    private static async Task VerifyVideosAsync(string root, PackedGamePackage packed, string profile, string stage, CancellationToken ct)
    {
        if (Directory.Exists(Path.Combine(root, "ResourcePatches"))
            && Directory.EnumerateFiles(Path.Combine(root, "ResourcePatches"))
                .Any(path => path.EndsWith(".pak", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException($"The '{profile}' video profile cannot verify resource patches; remove them or select full compatibility.");
        using var layout = JsonDocument.Parse(packed.Documents.GetText("packaging-layout.json"));
        if (!layout.RootElement.TryGetProperty("resources", out var resources) || resources.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("Cannot verify video requirements without the resource layout.");
        var types = new HashSet<string>(StringComparer.Ordinal);
        foreach (var resource in resources.EnumerateArray())
        {
            if (!resource.TryGetProperty("typeId", out var type) || type.ValueKind != JsonValueKind.String
                || string.IsNullOrWhiteSpace(type.GetString()))
                throw new InvalidDataException("Invalid resource type in the packaging layout.");
            types.Add(type.GetString()!);
        }
        var builder = new ResourceTypeCatalogBuilder();
        foreach (var type in types)
            if (type == "image-variants") builder.Add<DependentAssetMeta>(type);
            else builder.Add<AssetMeta>(type);
        var catalog = builder.Build();
        foreach (var part in packed.Manifest.BasePaks.Concat(packed.Manifest.Stories.SelectMany(story => story.Parts)))
        {
            ct.ThrowIfCancellationRequested();
            var bytes = await File.ReadAllBytesAsync(FileSystemPaths.ResolveRelativeFile(root, part.Path), ct);
            GalNet.Assets.Archive archive;
            try { archive = GalNet.Assets.Archive.Deserialize("assets", bytes, catalog, ct); }
            catch (KeyNotFoundException error)
            {
                throw new InvalidDataException("The resource layout does not describe all packaged resource types; video requirements cannot be verified.", error);
            }
            using (archive)
            {
                foreach (var video in archive.MetadataIndex.Where(item => item.TypeId == "video"))
                {
                    if (profile == "none")
                        throw new InvalidDataException($"The no-video profile cannot include video resource '{video.Path}' ({video.Id}).");
                    var file = archive.GetAsset(video.Id, ct) ?? throw new InvalidDataException($"Missing video resource '{video.Path}'.");
                    await VerifyVideoFormatAsync(file.ReadAllBytes(), video.Path, profile, stage, ct);
                }
            }
        }
    }

    private static async Task<JsonObject> VerifyApplicationAsync(string root, ApplicationPackageLayout layout, CancellationToken ct)
    {
        var manifest = JsonSerializer.Deserialize<JsonObject>(await File.ReadAllBytesAsync(Path.Combine(root, ManifestPath), ct), Options)
            ?? throw new InvalidDataException("Missing release manifest.");
        if (manifest["schemaVersion"]?.GetValue<int>() != 1 || manifest["runtime"]?.GetValue<string>() != layout.RuntimeIdentifier)
            throw new InvalidDataException("Application layout and release manifest disagree.");
        var entries = manifest["files"]?.Deserialize<List<GalpakFileEntry>>(Options)
            ?? throw new InvalidDataException("Missing release file index.");
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in entries)
        {
            if (!paths.Add(file.Path) || file.Path == ManifestPath) throw new InvalidDataException("Invalid or duplicate release payload path.");
            await VerifyFileAsync(root, file, ct);
        }
        if (!paths.Contains(layout.EntryPoint) || !paths.Contains(ApplicationPackageLayout.FileName)
            || Files(root).Any(path => path != ManifestPath && !paths.Contains(path)))
            throw new InvalidDataException("Application contains missing or undeclared payloads.");
        return manifest;
    }

    private static async Task VerifyContentAsync(string root, PackedGamePackage packed, CancellationToken ct)
    {
        var paths = new HashSet<string>(packed.Installation.Files.Select(file => file.Path), StringComparer.OrdinalIgnoreCase)
        { PackedGameDocuments.GameFileName };
        foreach (var file in packed.Installation.Files) await VerifyFileAsync(root, file, ct);
        foreach (var path in Files(root))
            if (!paths.Contains(path) && !(path.StartsWith("I18n/", StringComparison.Ordinal) && path.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                && !(path.StartsWith("ResourcePatches/", StringComparison.Ordinal) && path.EndsWith(".pak", StringComparison.OrdinalIgnoreCase)
                    && !path["ResourcePatches/".Length..].Contains('/')))
                throw new InvalidDataException($"Undeclared game content '{path}'.");
    }

    private static void VerifyContracts(string root, ApplicationPackageLayout layout, GameContentManifest content)
    {
        var contracts = content.ContractFiles;
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (contracts is null || !contracts.Any(file => file.Path == "GalNet.Project.Contracts.dll"))
            throw new InvalidDataException("Content has no project contract identity. Export it from a project with a contract source.");
        foreach (var contract in contracts)
            if (contract.Path != Path.GetFileName(contract.Path) || !paths.Add(contract.Path))
                throw new InvalidDataException("Invalid contract identity path.");
        foreach (var name in new[] { "GalNet.Core.dll", "GalNet.Contracts.Builtins.dll" })
        {
            var path = FileSystemPaths.ResolveRelativeFile(root, layout.ContractsDirectory + "/" + name);
            if (!File.Exists(path)) throw new InvalidDataException($"Runtime dependency is missing: '{name}'.");
            try
            {
                if (!string.Equals(System.Reflection.AssemblyName.GetAssemblyName(path).Name,
                    Path.GetFileNameWithoutExtension(name), StringComparison.Ordinal))
                    throw new InvalidDataException($"Runtime dependency has the wrong name: '{name}'.");
            }
            catch (BadImageFormatException error)
            { throw new InvalidDataException($"Runtime dependency is invalid: '{name}'.", error); }
        }
    }

    private static async Task VerifyFileAsync(string root, GalpakFileEntry file, CancellationToken ct)
    {
        var path = FileSystemPaths.ResolveRelativeFile(root, file.Path);
        FileSystemPaths.RequireNoLinks(path, "Payload files cannot use symbolic links.");
        await using var stream = File.OpenRead(path);
        if (file.Size < 0 || file.Sha256 is not { Length: 64 } || stream.Length != file.Size
            || Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, ct)) != file.Sha256)
            throw new InvalidDataException($"Payload checksum or size mismatch: '{file.Path}'.");
    }

    private static async Task<List<GalpakFileEntry>> CaptureFilesAsync(string root, CancellationToken ct)
    {
        var files = new List<GalpakFileEntry>();
        foreach (var relative in Files(root).Where(path => path != ManifestPath).Order(StringComparer.Ordinal))
        {
            await using var stream = File.OpenRead(FileSystemPaths.ResolveRelativeFile(root, relative));
            files.Add(new(relative, Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, ct)), stream.Length));
        }
        return files;
    }

    private static IEnumerable<string> Files(string root)
    {
        var directories = new Stack<string>(); directories.Push(root);
        while (directories.TryPop(out var directory))
            foreach (var path in Directory.EnumerateFileSystemEntries(directory))
            {
                var attributes = File.GetAttributes(path);
                if ((attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Package payloads cannot contain symbolic links.");
                if ((attributes & FileAttributes.Directory) != 0) directories.Push(path);
                else yield return Path.GetRelativePath(root, path).Replace('\\', '/');
            }
    }

    private static async Task CopyTreeAsync(string source, string target, CancellationToken ct)
    {
        FileSystemPaths.RequireNoLinks(source, "Input directories cannot use symbolic links.");
        Directory.CreateDirectory(target);
        foreach (var relative in Files(source))
        {
            ct.ThrowIfCancellationRequested();
            var destination = FileSystemPaths.ResolveRelativeFile(target, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            await using var input = File.OpenRead(FileSystemPaths.ResolveRelativeFile(source, relative));
            await using var output = File.Create(destination);
            await input.CopyToAsync(output, ct);
        }
        // Only enumerate directories recursively after Files has rejected every link.
        foreach (var directory in Directory.EnumerateDirectories(source, "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(Path.Combine(target, Path.GetRelativePath(source, directory)));
    }

    private static async Task ExtractRuntimeAsync(string source, string target, CancellationToken ct)
    {
        using var zip = ZipFile.OpenRead(source);
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Directory.CreateDirectory(target);
        foreach (var entry in zip.Entries)
        {
            ct.ThrowIfCancellationRequested();
            var relative = entry.FullName.TrimEnd('/');
            var destination = FileSystemPaths.ResolveRelativeFile(target, relative);
            if (!paths.Add(relative) || ((entry.ExternalAttributes >> 16) & 0xf000) == 0xa000
                || (entry.ExternalAttributes & (int)FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Runtime archive contains duplicate paths or symbolic links.");
            if (entry.FullName.EndsWith('/')) { Directory.CreateDirectory(destination); continue; }
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            await using var input = entry.Open();
            await using var output = File.Create(destination);
            await input.CopyToAsync(output, ct);
        }
    }

    private static async Task WriteZipAsync(string root, string target, CancellationToken ct)
    {
        using var zip = ZipFile.Open(target, ZipArchiveMode.Create);
        foreach (var directory in Directory.EnumerateDirectories(root, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
            zip.CreateEntry(Path.GetRelativePath(root, directory).Replace('\\', '/') + "/");
        foreach (var path in Files(root).Order(StringComparer.Ordinal))
        {
            ct.ThrowIfCancellationRequested();
            var entry = zip.CreateEntry(path, CompressionLevel.Optimal);
            await using var output = entry.Open();
            await using var input = File.OpenRead(FileSystemPaths.ResolveRelativeFile(root, path));
            await input.CopyToAsync(output, ct);
        }
    }
}
