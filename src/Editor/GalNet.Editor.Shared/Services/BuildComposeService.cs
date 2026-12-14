using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using GalNet.Assets;
using GalNet.Contracts.Builtins.Assets;
using GalNet.Contracts.Builtins.Gallery;
using GalNet.Editor.Abstraction.Commands;
using GalNet.Storage.FileSystem;

namespace GalNet.Editor.Shared.Services;

public sealed record BuildComposeRequest(string AppProject, string Content, string Output, string RuntimeIdentifier,
    string EntryPoint, string Version, string Configuration = "Release", string SampleFlavor = "Player",
    string? PublishProfile = null, string? SdkVersion = null, string? MiniaudioNativePath = null, string? MediaDirectory = null,
    string Compilation = "IL", string? MsBuildProperties = null);
public sealed record BuildProcessResult(int ExitCode, string OutputTail, string ErrorTail);
public sealed record BuildComposeStep(string Name, int? ExitCode, string StandardOutputLog, string StandardErrorLog);
public sealed record BuildComposeReport(string? SdkVersion, string LogDirectory, IReadOnlyList<BuildComposeStep> Steps,
    GameDistributionResult? Distribution);

public interface IBuildComposeProcessRunner
{
    Task<BuildProcessResult> RunAsync(string workingDirectory, IReadOnlyList<string> arguments,
        string stdoutLog, string stderrLog, CancellationToken cancellationToken);
}

/// <summary>Builds only explicitly selected application projects; content compilation stays a separate authoring operation.</summary>
public sealed partial class BuildComposeService(IBuildComposeProcessRunner? runner = null)
{
    private readonly IBuildComposeProcessRunner _runner = runner ?? new BuildComposeProcessRunner();

    public async Task<ToolResult> BuildAsync(BuildComposeRequest request, CancellationToken cancellationToken = default)
        => await BuildCoreAsync(request, false, null, false, cancellationToken);

    /// <summary>Builds an application and exports a saved authoring project before composing the result.</summary>
    public async Task<ToolResult> BuildProjectAsync(BuildComposeRequest request, CancellationToken cancellationToken = default)
        => await BuildCoreAsync(request, true, null, false, cancellationToken);

    /// <summary>Builds the app before capturing content with its published contract.</summary>
    public async Task<ToolResult> BuildWithContentAsync(BuildComposeRequest request,
        Func<string, string, CancellationToken, Task<string?>> exportContent, bool explicitContract = false, CancellationToken cancellationToken = default)
        => await BuildCoreAsync(request, false, exportContent, explicitContract, cancellationToken);

    private async Task<ToolResult> BuildCoreAsync(BuildComposeRequest request, bool authoringProject,
        Func<string, string, CancellationToken, Task<string?>>? exportContent, bool explicitContract, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (request.RuntimeIdentifier is "android-arm64" or "android-x64")
        {
            if (exportContent is not null) throw new NotSupportedException("Android app-contract export is not yet supported.");
            return await BuildAndroidAsync(request, authoringProject, cancellationToken);
        }
        var applicationInput = Path.GetFullPath(request.AppProject);
        var content = Path.GetFullPath(request.Content);
        var target = Path.GetFullPath(request.Output);
        if (request.RuntimeIdentifier is not ("win-x64" or "linux-x64")) throw new ArgumentException("Only win-x64/linux-x64 builds are supported.");
        var project = Directory.Exists(applicationInput)
            ? ApplicationTemplateProjects.Resolve(applicationInput, request.RuntimeIdentifier)
            : applicationInput;
        if (!project.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase) || !File.Exists(project))
            throw new ArgumentException("Select an existing application .csproj or a mapped template directory.");
        var linux = request.RuntimeIdentifier == "linux-x64";
        if (!target.EndsWith(linux ? ".tar.gz" : ".zip", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Output extension must match the target RID.");
        foreach (var value in new[] { request.Configuration, request.Version, request.SdkVersion, request.PublishProfile })
            if (value is not null && !Regex.IsMatch(value, @"\A[A-Za-z0-9][A-Za-z0-9_.-]*\z")) throw new ArgumentException("Invalid build configuration, version, SDK or profile.");
        if (request.SampleFlavor is not ("Player" or "Developer")) throw new ArgumentException("Select Player or Developer.");
        if (request.Compilation is not ("IL" or "R2R" or "AOT")) throw new ArgumentException("Select IL, R2R or AOT compilation.");
        var extraProperties = ParseProperties(request.MsBuildProperties);
        if (request.PublishProfile == "WindowsReadyToRun" && linux) throw new ArgumentException("WindowsReadyToRun is a win-x64 profile; use Desktop for Linux.");
        FileSystemPaths.ValidateRelativeFile(request.EntryPoint);
        if (request.EntryPoint.Contains('/') || request.EntryPoint.Any(char.IsControl)) throw new ArgumentException("Entry point must be a published apphost filename.");
        if (authoringProject ? !Directory.Exists(content) : !Directory.Exists(content) && !File.Exists(content))
            throw new FileNotFoundException(authoringProject ? "Game project directory was not found." : "Content input was not found.", content);
        if (linux && request.MediaDirectory is null) throw new ArgumentException("Linux builds require a prepared private media directory.");
        if (!linux && request.MediaDirectory is not null) throw new ArgumentException("Media directory is Linux-only.");
        if (request.PublishProfile is { } profile && !File.Exists(Path.Combine(Path.GetDirectoryName(project)!, "Properties/PublishProfiles", profile + ".pubxml")))
            throw new ArgumentException("The selected publish profile does not exist in the application project.");
        foreach (var input in new[] { applicationInput, project, content, request.MediaDirectory, request.MiniaudioNativePath })
        {
            if (input is null) continue;
            var path = Path.GetFullPath(input);
            FileSystemPaths.RequireNoLinks(path, "Build inputs cannot traverse links.");
            if (FileSystemPaths.IsSameOrChild(target, path)) throw new InvalidDataException("Output must be outside the inputs.");
        }
        if (request.MediaDirectory is { } media && !Directory.Exists(media)) throw new DirectoryNotFoundException("Media directory was not found.");
        if (request.MiniaudioNativePath is { } native && !File.Exists(native)) throw new FileNotFoundException("Native audio library was not found.", native);
        FileSystemPaths.RequireNoLinks(target, "Build output cannot traverse links.");
        if (File.Exists(target) || Directory.Exists(target)) throw new IOException("Build output already exists.");
        var parent = Path.GetDirectoryName(target)!;
        Directory.CreateDirectory(parent);
        var id = Guid.NewGuid().ToString("N");
        var stage = Path.Combine(parent, ".build-compose-" + id);
        var logs = target + ".build-logs-" + id;
        Directory.CreateDirectory(logs);
        var steps = new List<BuildComposeStep>();
        string? sdk = null;
        ToolResult Fail(string code, string message) => new("distribution.build-compose", false,
            new BuildComposeReport(sdk, logs, steps.ToArray(), null), [new(code, "error", message)]);
        async Task<BuildProcessResult> Run(string name, IReadOnlyList<string> arguments)
        {
            var stdout = Path.Combine(logs, name + "-stdout.log");
            var stderr = Path.Combine(logs, name + "-stderr.log");
            var index = steps.Count;
            steps.Add(new(name, null, stdout, stderr));
            var result = await _runner.RunAsync(Path.GetDirectoryName(project)!, arguments, stdout, stderr, cancellationToken);
            steps[index] = new(name, result.ExitCode, stdout, stderr);
            return result;
        }
        try
        {
            BuildProcessResult sdkResult;
            try { sdkResult = await Run("sdk", ["--version"]); }
            catch (System.ComponentModel.Win32Exception error) { return Fail("build.sdkUnavailable", error.Message); }
            if (sdkResult.ExitCode != 0) return Fail("build.sdkUnavailable", $"dotnet --version failed ({sdkResult.ExitCode}). See build logs.");
            sdk = sdkResult.OutputTail.Trim().Split('\n').Last().Trim();
            if (!Regex.IsMatch(sdk, @"\A\d+\.\d+\.\d+(?:-[A-Za-z0-9.-]+)?\z")) return Fail("build.sdkUnavailable", "dotnet did not report an SDK version.");
            if (request.SdkVersion is { } expected && sdk != expected) return Fail("build.sdkMismatch", $"Expected SDK {expected}, resolved {sdk}.");
            var publish = Path.Combine(stage, "publish");
            var args = new List<string> { "publish", project, "-c", request.Configuration, "-r", request.RuntimeIdentifier,
                "--self-contained", "true", "-o", publish, "-p:UseAppHost=true", "-p:PublishSingleFile=false",
                "-p:PublishAot=" + (request.Compilation == "AOT" ? "true" : "false"),
                "-p:PublishReadyToRun=" + (request.Compilation == "R2R" ? "true" : "false"),
                "-p:PublishTrimmed=" + (request.Compilation == "AOT" ? "true" : "false"),
                "-p:RestoreLockedMode=true", "-p:NuGetAudit=false",
                "-p:UseSharedCompilation=false", "-m:1", "-nr:false", "-p:Version=" + request.Version,
                "-p:EnableGameDebugging=" + (request.SampleFlavor == "Developer" ? "true" : "false"),
                "-p:EnableLaunchArguments=true" };
            if (request.Compilation == "AOT")
            {
                if (authoringProject || exportContent is not null)
                    args.Add("-p:GalNetAotContractSnapshotDirectory=" + EscapeMsBuild(Path.Combine(stage, "editor-contracts")));
                args.Add("-p:IlcTreatWarningsAsErrors=true");
                args.Add("-p:ILLinkTreatWarningsAsErrors=true");
                args.Add("-p:RestorePackagesWithLockFile=false");
                args.Add("-p:RestoreLockedMode=false");
                args.Add("-p:NuGetLockFilePath=" + EscapeMsBuild(Path.Combine(stage, "unused.lock.json")));
            }
            if (request.PublishProfile is { } selected) args.Add("-p:PublishProfile=" + selected);
            if (request.PublishProfile == "Desktop") args.Add("-p:GalNetDesktopPublishTarget=" + request.RuntimeIdentifier);
            if (request.MiniaudioNativePath is { } library) args.Add("-p:GalNetMiniaudioNativePath=" + EscapeMsBuild(Path.GetFullPath(library)));
            args.AddRange(extraProperties);
            // Restore separately: publish's implicit restore can clear the RID for
            // portable analyzer references even though the selected profile lock is RID-specific.
            var restoreArgs = new List<string> { "restore", project,
                "-p:RuntimeIdentifier=" + request.RuntimeIdentifier, "-p:Configuration=" + request.Configuration,
                "-p:SelfContained=true", "-m:1", "-nr:false" };
            restoreArgs.AddRange(args.Where(argument => argument.StartsWith("-p:", StringComparison.Ordinal)));
            // Preserve the established Windows profile's locked RID graph (as in
            // Publish.ps1). Desktop's portable analyzer lock must not inherit the
            // plural RuntimeIdentifiers property introduced by restore -r.
            if (request.PublishProfile == "WindowsReadyToRun") restoreArgs.AddRange(["-r", request.RuntimeIdentifier]);
            var restored = await Run("restore", restoreArgs);
            if (restored.ExitCode != 0) return Fail("build.restoreFailed", $"dotnet restore failed ({restored.ExitCode}). See build logs.");
            args.Add("--no-restore");
            var built = await Run("publish", args);
            if (built.ExitCode != 0) return Fail("build.publishFailed", $"dotnet publish failed ({built.ExitCode}). See build logs.");
            if (authoringProject) explicitContract = ProjectContractSource.HasExplicitContract(content);
            string? contractWarning = null;
            var publishedContracts = request.Compilation == "AOT" ? Path.Combine(stage, "editor-contracts") : publish;
            if ((authoringProject || exportContent is not null) &&
                !File.Exists(Path.Combine(publishedContracts, ProjectSchemaContext.AssemblyFileName)))
            {
                using var fallback = explicitContract ? ProjectSchemaContext.Load(content)
                    : ProjectSchemaContext.LoadContractsDirectory(Path.Combine(AppContext.BaseDirectory, "DefaultContracts"));
                Directory.CreateDirectory(publishedContracts);
                File.Copy(fallback.AssemblyPath, Path.Combine(publishedContracts, ProjectSchemaContext.AssemblyFileName));
                if (!explicitContract) contractWarning = "Application contract was not found; the default contract was used.";
            }
            var runtime = Path.Combine(stage, linux ? "runtime.tar.gz" : "runtime");
            var runtimeOptions = new PublishedApplicationOptions(request.RuntimeIdentifier, request.EntryPoint, request.Version,
                request.SampleFlavor, request.MediaDirectory, NativeAot: request.Compilation == "AOT", ReadyToRun: request.Compilation == "R2R");
            if (linux) await GameDistributionComposer.PreparePublishedRuntimeAsync(publish, runtime, runtimeOptions, cancellationToken);
            else await GameDistributionComposer.PreparePublishedRuntimeDirectoryAsync(publish, runtime, runtimeOptions, cancellationToken);
            var preparedContent = content;
            if (exportContent is not null)
            {
                preparedContent = Path.Combine(stage, "content");
                var contractDirectory = request.Compilation == "AOT" ? Path.Combine(stage, "editor-contracts") : publish;
                var error = await exportContent(contractDirectory, preparedContent, cancellationToken);
                if (error is not null) return Fail("build.contentExportFailed", error);
            }
            else if (authoringProject)
            {
                var contractDirectory = request.Compilation == "AOT" ? Path.Combine(stage, "editor-contracts") : publish;
                using var schema = explicitContract ? ProjectSchemaContext.Load(content) : ProjectSchemaContext.LoadContractsDirectory(contractDirectory);
                var types = BuiltinResourceTypes.CreateCatalog();
                var projectName = Path.GetFileName(Path.TrimEndingDirectorySeparator(content));
                preparedContent = Path.Combine(stage, "content");
                var exported = await GamePackageExporter.ExportDirectoryAsync(projectName, projectName, content, preparedContent,
                    types, BuiltinGalleryTypes.CreateCatalog(types), schema.Catalog, schema.Configurations, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                if (!exported.Success) return Fail("build.contentExportFailed", exported.Error ?? "Game content export failed.");
            }
            var distribution = await GameDistributionComposer.ComposeAsync(runtime, preparedContent, target, cancellationToken);
            return new("distribution.build-compose", true, new BuildComposeReport(sdk, logs, steps.ToArray(), distribution), contractWarning is null ? [] : [new("contract.fallback", "warning", contractWarning)]);
        }
        catch (OperationCanceledException error)
        {
            error.Data["buildReport"] = new BuildComposeReport(sdk, logs, steps.ToArray(), null);
            throw;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or System.Text.Json.JsonException
            or ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        { return Fail("build.failed", error.Message); }
        finally
        {
            if (Directory.Exists(stage)) Directory.Delete(stage, recursive: true);
        }
    }

    private static string EscapeMsBuild(string value) => string.Concat(value.Select(character => "%*?@$();,'".Contains(character)
        ? "%" + ((int)character).ToString("X2", System.Globalization.CultureInfo.InvariantCulture) : character.ToString()));

    private static List<string> ParseProperties(string? json)
    {
        if (json is null) return [];
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Object) throw new ArgumentException("MSBuild properties must be a JSON object.");
        var result = new List<string>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var property in document.RootElement.EnumerateObject())
        {
            if (!Regex.IsMatch(property.Name, @"\A[A-Za-z_][A-Za-z0-9_.-]*\z") || !names.Add(property.Name))
                throw new ArgumentException("MSBuild property names must be unique valid identifiers.");
            if (new[] { "PublishAot", "PublishReadyToRun", "PublishTrimmed", "Version", "Configuration", "RuntimeIdentifier",
                    "PublishProfile", "EnableGameDebugging", "IlcTreatWarningsAsErrors", "ILLinkTreatWarningsAsErrors" }
                .Append("GalNetAotContractSnapshotDirectory").Contains(property.Name, StringComparer.OrdinalIgnoreCase))
                throw new ArgumentException($"Set '{property.Name}' using its CLI option; AOT linker warnings remain errors.");
            var value = property.Value.ValueKind switch
            {
                JsonValueKind.String => property.Value.GetString()!,
                JsonValueKind.True => "true",
                JsonValueKind.False => "false",
                JsonValueKind.Number => property.Value.GetRawText(),
                _ => throw new ArgumentException("MSBuild property values must be strings, numbers or booleans.")
            };
            result.Add("-p:" + property.Name + "=" + EscapeMsBuild(value));
        }
        return result;
    }
}

public sealed class BuildComposeProcessRunner : IBuildComposeProcessRunner
{
    public async Task<BuildProcessResult> RunAsync(string workingDirectory, IReadOnlyList<string> arguments,
        string stdoutLog, string stderrLog, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var start = new ProcessStartInfo("dotnet") { WorkingDirectory = workingDirectory, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        start.Environment["DOTNET_NOLOGO"] = "1";
        start.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
        using var process = new Process { StartInfo = start };
        using var stdout = new StreamWriter(stdoutLog);
        using var stderr = new StreamWriter(stderrLog);
        process.Start();
        static async Task<string> Drain(StreamReader reader, StreamWriter writer)
        {
            var tail = "";
            while (await reader.ReadLineAsync() is { } line)
            {
                await writer.WriteLineAsync(line);
                tail += line + "\n";
                if (tail.Length > 8192) tail = tail[^8192..];
            }
            return tail;
        }
        var output = Drain(process.StandardOutput, stdout);
        var errors = Drain(process.StandardError, stderr);
        try { await process.WaitForExitAsync(cancellationToken); }
        catch (OperationCanceledException)
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) when (process.HasExited) { }
            await process.WaitForExitAsync(CancellationToken.None);
            await Task.WhenAll(output, errors);
            throw;
        }
        return new(process.ExitCode, await output, await errors);
    }
}
