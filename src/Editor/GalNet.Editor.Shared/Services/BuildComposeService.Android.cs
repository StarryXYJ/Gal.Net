using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using GalNet.Assets;
using GalNet.Contracts.Builtins.Assets;
using GalNet.Contracts.Builtins.Gallery;
using GalNet.Core.Serialization;
using GalNet.Editor.Abstraction.Commands;
using GalNet.Storage.FileSystem;

namespace GalNet.Editor.Shared.Services;

public sealed partial class BuildComposeService
{
    private async Task<ToolResult> BuildAndroidAsync(BuildComposeRequest request, bool authoringProject, CancellationToken ct)
    {
        var input = Path.GetFullPath(request.AppProject);
        var content = Path.GetFullPath(request.Content);
        var target = Path.GetFullPath(request.Output);
        var project = Directory.Exists(input) ? ApplicationTemplateProjects.Resolve(input, request.RuntimeIdentifier) : input;
        if (!project.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase) || !File.Exists(project))
            throw new ArgumentException("Select an existing Android project or mapped template.");
        if (!target.EndsWith(".apk", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Android output must be an APK.");
        if (request.Compilation is not ("IL" or "MonoAOT" or "AOT")) throw new ArgumentException("Select IL, MonoAOT or AOT for Android.");
        if (request.SampleFlavor != "Player" || request.PublishProfile is not null || request.MediaDirectory is not null || request.MiniaudioNativePath is not null)
            throw new ArgumentException("Android requires the bound Player configuration and Android native audio.");
        foreach (var value in new[] { request.Configuration, request.Version, request.SdkVersion })
            if (value is not null && !Regex.IsMatch(value, @"\A[A-Za-z0-9][A-Za-z0-9_.-]*\z")) throw new ArgumentException("Invalid build configuration, version or SDK.");
        if (authoringProject ? !Directory.Exists(content) : !Directory.Exists(content) && !File.Exists(content))
            throw new FileNotFoundException("Game content was not found.", content);
        foreach (var path in new[] { input, project, content })
        {
            FileSystemPaths.RequireNoLinks(path, "Build inputs cannot traverse links.");
            if (FileSystemPaths.IsSameOrChild(target, path)) throw new InvalidDataException("Output must be outside the inputs.");
        }
        FileSystemPaths.RequireNoLinks(target, "Build output cannot traverse links.");
        if (File.Exists(target) || Directory.Exists(target)) throw new IOException("Build output already exists.");
        var extra = ParseProperties(request.MsBuildProperties);
        string[] reserved = ["GalNetAndroidCompilation", "UseMonoRuntime", "RunAOTCompilation", "GalNetGamePackage", "GalNetBoundProjectId", "GalNetPlayerMode", "GalNetVideoCheckTool", "GalNetEmitAotContracts", "RestorePackagesWithLockFile", "RestoreLockedMode", "EnableLaunchArguments"];
        if (extra.Any(arg => reserved.Any(name => arg.StartsWith("-p:" + name + "=", StringComparison.OrdinalIgnoreCase))))
            throw new ArgumentException("Android compilation and content properties are controlled by the export options.");

        var parent = Path.GetDirectoryName(target)!;
        Directory.CreateDirectory(parent);
        var id = Guid.NewGuid().ToString("N");
        var stage = Path.Combine(parent, ".build-android-" + id);
        var logs = target + ".build-logs-" + id;
        Directory.CreateDirectory(logs);
        var steps = new List<BuildComposeStep>();
        string? sdk = null;
        ToolResult Fail(string code, string message) => new("distribution.build-compose", false,
            new BuildComposeReport(sdk, logs, steps.ToArray(), null), [new(code, "error", message)]);
        async Task<BuildProcessResult> Run(string name, IReadOnlyList<string> args)
        {
            var stdout = Path.Combine(logs, name + "-stdout.log");
            var stderr = Path.Combine(logs, name + "-stderr.log");
            var index = steps.Count;
            steps.Add(new(name, null, stdout, stderr));
            var result = await _runner.RunAsync(Path.GetDirectoryName(project)!, args, stdout, stderr, ct);
            steps[index] = new(name, result.ExitCode, stdout, stderr);
            return result;
        }
        try
        {
            Directory.CreateDirectory(stage);
            var source = content;
            if (authoringProject)
            {
                using var schema = ProjectSchemaContext.Load(content);
                var types = BuiltinResourceTypes.CreateCatalog();
                source = Path.Combine(stage, "exported");
                var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(content));
                var exported = await GamePackageExporter.ExportDirectoryAsync(name, name, content, source, types,
                    BuiltinGalleryTypes.CreateCatalog(types), schema.Catalog, schema.Configurations, ct);
                if (!exported.Success) return Fail("build.contentExportFailed", exported.Error ?? "Game content export failed.");
            }
            var package = Path.Combine(stage, "game.galpak");
            if (Directory.Exists(source))
            {
                await GameDistributionComposer.VerifyContentVideoProfileAsync(source, Path.Combine(stage, "source-check"), ct);
                await CreateAndroidPackageAsync(source, package, ct);
            }
            else File.Copy(source, package);
            var videoProfile = await GameDistributionComposer.VerifyContentVideoProfileAsync(package, Path.Combine(stage, "video-check"), ct);
            var installed = await GalpakInstaller.InstallAsync(package, Path.Combine(stage, "content"), ct);
            var packed = PackedGameDocuments.ReadGame(await File.ReadAllBytesAsync(Path.Combine(installed, PackedGameDocuments.GameFileName), ct));

            var sdkResult = await Run("sdk", ["--version"]);
            if (sdkResult.ExitCode != 0) return Fail("build.sdkUnavailable", "dotnet --version failed. See build logs.");
            sdk = sdkResult.OutputTail.Trim().Split('\n').Last().Trim();
            if (!Regex.IsMatch(sdk, @"\A\d+\.\d+\.\d+(?:-[A-Za-z0-9.-]+)?\z") || request.SdkVersion is { } expected && sdk != expected)
                return Fail("build.sdkMismatch", "The resolved .NET SDK version is invalid or does not match the requested version.");
            var publish = Path.Combine(stage, "publish");
            var properties = new List<string> { "-p:GalNetAndroidCompilation=" + request.Compilation,
                "-p:PublishAot=" + (request.Compilation == "AOT" ? "true" : "false"),
                "-p:UseMonoRuntime=" + (request.Compilation == "AOT" ? "false" : "true"),
                "-p:RunAOTCompilation=" + (request.Compilation == "MonoAOT" ? "true" : "false"),
                "-p:Version=" + request.Version, "-p:GalNetPlayerMode=Bound", "-p:GalNetBoundProjectId=" + EscapeMsBuild(packed.Manifest.ProjectId),
                "-p:GalNetGamePackage=" + EscapeMsBuild(package), "-p:UseSharedCompilation=false", "-p:NuGetAudit=false" };
            var checker = new[] { "GalNet.Editor.Headless.dll", "GalNet.Editor.Headless.exe", "GalNet.Editor.Headless" }
                .Select(name => Path.Combine(AppContext.BaseDirectory, name)).FirstOrDefault(File.Exists);
            if (checker is not null) properties.Add("-p:GalNetVideoCheckTool=" + EscapeMsBuild(checker));
            if (request.Compilation == "AOT") properties.AddRange(["-p:GalNetEmitAotContracts=true", "-p:RestorePackagesWithLockFile=false", "-p:RestoreLockedMode=false",
                "-p:NuGetLockFilePath=" + EscapeMsBuild(Path.Combine(stage, "unused.lock.json"))]);
            properties.AddRange(extra);
            var restore = new List<string> { "restore", project, "-p:RuntimeIdentifier=" + request.RuntimeIdentifier, "-p:Configuration=" + request.Configuration, "-m:1", "-nr:false" };
            restore.AddRange(properties);
            if (request.Compilation != "AOT") restore.Add("--locked-mode");
            if ((await Run("restore", restore)).ExitCode != 0) return Fail("build.restoreFailed", "Android restore failed. See build logs.");
            var args = new List<string> { "publish", project, "-c", request.Configuration, "-r", request.RuntimeIdentifier, "--no-restore", "-o", publish, "-m:1", "-nr:false" };
            args.AddRange(properties);
            if ((await Run("publish", args)).ExitCode != 0) return Fail("build.publishFailed", "Android publish failed. See build logs.");

            var roots = new List<string> { Path.Combine(Path.GetDirectoryName(project)!, "bin", request.Configuration, "net10.0-android", request.RuntimeIdentifier) };
            var intermediate = Path.Combine(Path.GetDirectoryName(project)!, "obj", request.Configuration, "net10.0-android", request.RuntimeIdentifier);
            if (request.Compilation == "AOT") roots.Add(Path.Combine(intermediate, "galnet-aot-contracts"));
            else roots.AddRange(new[] { Path.Combine(intermediate, "linked"), Path.Combine(intermediate, "linked", "shrunk") }.Where(Directory.Exists));
            await VerifyAndroidContractsAsync(packed.Manifest.ContractFiles, roots, ct);
            var apks = Directory.GetFiles(publish, "*-Signed.apk", SearchOption.AllDirectories);
            if (apks.Length != 1) throw new InvalidDataException("Android publish must produce exactly one signed APK.");
            await VerifyAndroidApkAsync(apks[0], package, request, videoProfile, ct);
            string sha;
            await using (var stream = File.OpenRead(apks[0])) sha = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, ct));
            File.Move(apks[0], target, false);
            return new("distribution.build-compose", true, new BuildComposeReport(sdk, logs, steps.ToArray(),
                new GameDistributionResult(target, sha, packed.Manifest.ProjectId, packed.Manifest.BuildId)), []);
        }
        catch (OperationCanceledException error)
        {
            error.Data["buildReport"] = new BuildComposeReport(sdk, logs, steps.ToArray(), null);
            throw;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        { return Fail("build.failed", error.Message); }
        finally { if (Directory.Exists(stage)) Directory.Delete(stage, recursive: true); }
    }

    private static async Task CreateAndroidPackageAsync(string source, string package, CancellationToken ct)
    {
        var packed = PackedGameDocuments.ReadGame(await File.ReadAllBytesAsync(Path.Combine(source, PackedGameDocuments.GameFileName), ct));
        foreach (var directory in new[] { "I18n", "ResourcePatches", "StoryPatches" })
        {
            var path = Path.Combine(source, directory);
            if (!Directory.Exists(path)) continue;
            FileSystemPaths.RequireNoLinks(path, "Content cannot use symbolic links.");
            var pending = new Stack<string>();
            pending.Push(path);
            while (pending.TryPop(out var current))
                foreach (var entry in Directory.EnumerateFileSystemEntries(current))
                {
                    FileSystemPaths.RequireNoLinks(entry, "Content cannot use symbolic links.");
                    if (Directory.Exists(entry)) pending.Push(entry);
                    else throw new InvalidDataException("Android packaging of installed overlays is not supported; use the original galpak.");
                }
        }
        await using var output = File.Create(package);
        using var zip = new ZipArchive(output, ZipArchiveMode.Create);
        foreach (var relative in packed.Installation.Files.Select(file => file.Path).Append(PackedGameDocuments.GameFileName))
        {
            ct.ThrowIfCancellationRequested();
            var path = FileSystemPaths.ResolveRelativeFile(source, relative);
            FileSystemPaths.RequireNoLinks(path, "Content cannot use symbolic links.");
            var entry = zip.CreateEntry("pak/" + relative, CompressionLevel.NoCompression);
            await using var input = File.OpenRead(path);
            await using var destination = entry.Open();
            await input.CopyToAsync(destination, ct);
        }
    }

    private static Task VerifyAndroidContractsAsync(IReadOnlyList<GalpakFileEntry> contracts, IEnumerable<string> roots, CancellationToken ct)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var contract in contracts)
            if (contract.Path != Path.GetFileName(contract.Path) || !names.Add(contract.Path))
                throw new InvalidDataException("Invalid content contract identity.");
        foreach (var root in roots)
            foreach (var name in new[] { "GalNet.Core.dll", "GalNet.Contracts.Builtins.dll" })
            {
                ct.ThrowIfCancellationRequested();
                var path = Path.Combine(root, name);
                if (!File.Exists(path)) throw new InvalidDataException($"Android runtime dependency is missing: '{name}'.");
                try
                {
                    if (!string.Equals(System.Reflection.AssemblyName.GetAssemblyName(path).Name,
                        Path.GetFileNameWithoutExtension(name), StringComparison.Ordinal))
                        throw new InvalidDataException($"Android runtime dependency has the wrong name: '{name}'.");
                }
                catch (BadImageFormatException error)
                { throw new InvalidDataException($"Android runtime dependency is invalid: '{name}'.", error); }
            }
        return Task.CompletedTask;
    }

    private static async Task VerifyAndroidApkAsync(string apk, string package, BuildComposeRequest request, string videoProfile, CancellationToken ct)
    {
        using var zip = ZipFile.OpenRead(apk);
        var asset = zip.GetEntry("assets/game.galpak") ?? throw new InvalidDataException("Android APK is missing its game package.");
        await using var input = asset.Open();
        await using var expected = File.OpenRead(package);
        var actualHash = await SHA256.HashDataAsync(input, ct);
        var expectedHash = await SHA256.HashDataAsync(expected, ct);
        if (!actualHash.AsSpan().SequenceEqual(expectedHash))
            throw new InvalidDataException("Android APK contains a different game package.");
        var abi = request.RuntimeIdentifier == "android-arm64" ? "arm64-v8a" : "x86_64";
        var names = zip.Entries.Select(entry => entry.FullName).ToArray();
        if (names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Length ||
            names.Any(name => name.StartsWith("lib/", StringComparison.Ordinal) && name.EndsWith(".so", StringComparison.Ordinal) && !name.StartsWith($"lib/{abi}/", StringComparison.Ordinal)))
            throw new InvalidDataException("Android APK contains duplicate entries or an unexpected ABI.");
        var mono = names.Contains($"lib/{abi}/libmonosgen-2.0.so", StringComparer.Ordinal);
        var monoAot = names.Any(name => name.StartsWith($"lib/{abi}/libaot-", StringComparison.Ordinal));
        if (request.Compilation == "IL" && (!mono || monoAot) || request.Compilation == "MonoAOT" && (!mono || !monoAot)
            || request.Compilation == "AOT" && (mono || monoAot))
            throw new InvalidDataException("Android APK runtime does not match the selected compilation mode.");
        var vlc = zip.GetEntry($"lib/{abi}/libvlc.so");
        if ((videoProfile == "none") != (vlc is null)) throw new InvalidDataException("Android APK VLC payload does not match the selected video profile.");
        var expectedVlc = (videoProfile, abi) switch
        {
            ("basic", "arm64-v8a") => "77b9ede15d34285a99222f0ce77f0d8f098df45da0ef49a8f0289673ba7fd8ba",
            ("basic", "x86_64") => "9b726572b25ddc80eb32254a067381942c50696bc4bd1f7c61c6bbe657ddc728",
            ("extended", "arm64-v8a") => "e632948ff9070c3d46217d763c72cf28e510fc34608eafd345667e1c8c620399",
            ("extended", "x86_64") => "76bcb0c8d9d59d342655043f53a4e9046201bf94cebee9ad36f0304edf4b8e8a",
            _ => null
        };
        if (expectedVlc is not null)
        {
            await using var library = vlc!.Open();
            if (Convert.ToHexStringLower(await SHA256.HashDataAsync(library, ct)) != expectedVlc)
                throw new InvalidDataException("Android APK contains an unexpected VLC payload.");
        }
    }
}
