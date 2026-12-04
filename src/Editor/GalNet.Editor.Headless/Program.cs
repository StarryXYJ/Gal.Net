using System.Text.Json;
using System.Text.Json.Serialization;
using GalNet.Assets;
using GalNet.Contracts.Builtins.Assets;
using GalNet.Contracts.Builtins.Gallery;
using GalNet.Core.Assets;
using GalNet.Core.Entry;
using GalNet.Editor.Abstraction.Commands;
using GalNet.Editor.Shared.Commands;
using GalNet.Editor.Shared.Services;
using GalNet.Storage.FileSystem;

namespace GalNet.Editor.Headless;

internal static class Program
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };
    private static string _operationId = "cli";

    public static async Task<int> Main(string[] args)
    {
        try
        {
            var operations = new ToolOperationCatalog();
            var invocation = CliInvocation.Parse(operations, args);
            _operationId = invocation.Definition.OperationId;
            if (_operationId == "help")
            {
                var definitions = ToolHelp.Select(operations, invocation);
                if (invocation.Has("--json"))
                    WriteJson(new { total = definitions.Count, operations = definitions });
                else Console.Out.Write(ToolHelp.RenderText(definitions, invocation.Positionals.Count != 0));
                return 0;
            }
            if (_operationId == "galpak.install")
            {
                var directory = await GalpakInstaller.InstallAsync(invocation.Positionals[0], invocation.Get("--output"));
                WriteJson(new ToolResult(_operationId, true, new GalpakInstallReport(directory), []));
                return 0;
            }
            if (_operationId == "localization.convert")
            {
                var inputPath = invocation.Positionals[0];
                var info = new FileInfo(inputPath);
                if (info.Length > 8 * 1024 * 1024) throw new InvalidDataException("Exchange file exceeds 8 MiB.");
                var input = LocalizationExchange.Parse(await File.ReadAllTextAsync(inputPath), "en-US");
                if (input.ProjectId is null) throw new InvalidDataException("Expected a translation template, not flat runtime JSON.");
                var translations = input.Rows.Where(row => row.Translation is not null).ToDictionary(row => row.Key, row => row.Translation!, StringComparer.Ordinal);
                var json = JsonSerializer.Serialize(translations, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
                var output = Path.GetFullPath(invocation.Get("--output")!);
                if (!Path.GetFileName(output).Equals(input.TargetLocale + ".json", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Output filename must match the target culture, for example ja-JP.json.");
                var temporary = output + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    await File.WriteAllTextAsync(temporary, json, new System.Text.UTF8Encoding(false));
                    File.Move(temporary, output, false);
                }
                finally { if (File.Exists(temporary)) File.Delete(temporary); }
                WriteJson(new ToolResult(_operationId, true, new { output, targetLocale = input.TargetLocale, total = input.Rows.Length, translated = translations.Count, missing = input.Rows.Length - translations.Count }, []));
                return 0;
            }
            if (_operationId == "game.inspect")
            {
                var descriptor = InstalledGameDescriptor.Read(invocation.Positionals[0]);
                WriteJson(new ToolResult(_operationId, true, descriptor, []));
                return 0;
            }
            if (_operationId == "distribution.compose")
            {
                var result = await GameDistributionComposer.ComposeAsync(invocation.Get("--runtime")!, invocation.Get("--content")!, invocation.Get("--output")!);
                WriteJson(new ToolResult(_operationId, true, result, []));
                return 0;
            }
            if (_operationId == "distribution.video-check")
            {
                var content = Path.GetFullPath(invocation.Get("--content")!);
                var output = invocation.Get("--profile-output");
                if (output is not null)
                {
                    output = Path.GetFullPath(output);
                    FileSystemPaths.RequireNoLinks(output, "Video profile output cannot use symbolic links.");
                    if (FileSystemPaths.IsSameOrChild(output, content))
                        throw new InvalidDataException("Video profile output must be outside the content input.");
                }
                var profile = await GameDistributionComposer.VerifyContentVideoProfileAsync(content, invocation.Get("--work")!);
                if (output is not null)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(output)!);
                    await using var stream = new FileStream(output, FileMode.CreateNew, FileAccess.Write);
                    await using var writer = new StreamWriter(stream, new System.Text.UTF8Encoding(false));
                    await writer.WriteLineAsync(profile);
                }
                WriteJson(new ToolResult(_operationId, true, new { videoProfile = profile }, []));
                return 0;
            }
            if (_operationId == "distribution.build-compose")
            {
                var contentInput = invocation.Get("--content");
                var gameProject = invocation.Get("--game-project");
                if ((contentInput is null) == (gameProject is null)) return Fail("Specify exactly one of --content or --game-project.");
                var runtimeId = invocation.Get("--runtime-id")!;
                var entryPoint = invocation.Get("--entry-point");
                if (entryPoint is null && !runtimeId.StartsWith("android-", StringComparison.Ordinal)) return Fail("--entry-point is required for desktop builds.");
                using var cancellation = new CancellationTokenSource();
                ConsoleCancelEventHandler cancel = (_, e) => { e.Cancel = true; cancellation.Cancel(); };
                Console.CancelKeyPress += cancel;
                try
                {
                    var request = new BuildComposeRequest(invocation.Get("--app-project")!,
                        contentInput ?? gameProject!, invocation.Get("--output")!, runtimeId,
                        entryPoint ?? "android", invocation.Get("--version")!, invocation.Get("--configuration") ?? "Release",
                        invocation.Get("--sample-flavor") ?? "Player", invocation.Get("--publish-profile"), invocation.Get("--sdk-version"),
                        invocation.Get("--miniaudio-native"), invocation.Get("--media-directory"),
                        invocation.Get("--compilation") ?? "IL", invocation.Get("--msbuild-properties"));
                    var service = new BuildComposeService();
                    var result = gameProject is null ? await service.BuildAsync(request, cancellation.Token)
                        : await service.BuildProjectAsync(request, cancellation.Token);
                    WriteJson(result);
                    return result.Success ? 0 : 5;
                }
                catch (OperationCanceledException error)
                {
                    WriteJson(new ToolResult(_operationId, false, error.Data["buildReport"], [new("build.cancelled", "error", "Build cancelled; owned build processes were stopped.")]));
                    return 130;
                }
                finally { Console.CancelKeyPress -= cancel; }
            }
            args = new[] { _operationId }.Concat(invocation.Positionals)
                .Concat(invocation.Options.SelectMany(pair => new[] { pair.Key, pair.Value })).ToArray();



            if (args[0].Equals("project.create", StringComparison.OrdinalIgnoreCase))
            {
                var projectRoot = Path.GetFullPath(invocation.Positionals[0]);
                var contract = invocation.Get("--contracts") is { } selected ? Path.GetFullPath(selected) : null;
                var application = invocation.Get("--app") is { } app ? Path.GetFullPath(app) : null;
                var (directory, warning) = ProjectContractSource.Resolve(projectRoot, contract, application, Path.Combine(AppContext.BaseDirectory, "DefaultContracts"));
                using var prepared = contract is null ? null : ProjectContractSource.Prepare(directory);
                var reference = new ProjectContractReference(Contract: contract is null ? null : "Contracts/" + ProjectSchemaContext.AssemblyFileName,
                    Application: application is null ? null : Path.GetRelativePath(projectRoot, application));
                var result = await EditorProjectCreator.CreateAsync(new(projectRoot, invocation.Get("--name"), prepared?.DirectoryPath ?? directory,
                    invocation.Has("--dry-run"), reference));
                if (warning is not null) result = result with { Diagnostics = [.. result.Diagnostics, new("contract.fallback", "warning", warning)] };
                WriteJson(result);
                return result.Success ? 0 : 4;
            }
            if (args.Length < 2) return Fail("A project path is required.");

            var verb = args[0].ToLowerInvariant();
            var projectPath = Path.GetFullPath(args[1]);
            if (RunQuery(projectPath, invocation) is { } queryResult)
            {
                WriteJson(queryResult);
                return queryResult.Success ? 0 : queryResult.Diagnostics.Any(item => item.Code == "object.notFound") ? 3 : 4;
            }
            if (_operationId is "schema.list" or "schema.show")
            {
                using var schema = ProjectSchemaContext.Load(projectPath);
                if (schema.SourceWarning is { } schemaWarning) Console.Error.WriteLine(schemaWarning);
                var result = ProjectSchemaQueryService.Describe(schema,
                    _operationId == "schema.show" ? invocation.Positionals[1] : null,
                    invocation.Get("--kind"), invocation.Get("--category"),
                    invocation.GetValue("--offset")?.GetInt32() ?? 0,
                    invocation.GetValue("--limit")?.GetInt32());
                WriteJson(result);
                return result.Success ? 0 : 3;
            }
            if (_operationId is "project.validate" or "graph.validate" or "group.validate")
            {
                var scope = _operationId.Split('.')[0];
                var result = new ProjectValidationService(projectPath, scope == "graph" ? invocation.Get("--file") ?? "Graph/graph.json" : "Graph/graph.json").Validate(scope,
                    new GroupSelector(invocation.Get("--id"), invocation.Get("--file")), invocation.Has("--structure-only"));
                WriteJson(result);
                return result.Success ? 0 : result.Diagnostics.Any(item => item.Code == "contract.load") ? 1 : 4;
            }
            if (_operationId == "group.compile")
            {
                var result = await new GroupCompileService(projectPath).CompileAsync(new(
                    new GroupSelector(invocation.Get("--id"), invocation.Get("--file")), invocation.Get("--output"), invocation.Has("--dry-run")));
                WriteJson(result);
                return result.Success ? 0 : result.Diagnostics.Any(item => item.Code == "contract.load") ? 1 : result.Diagnostics.Any(item => item.Code == "object.notFound") ? 3 : 5;
            }
            using var projectSchema = ProjectSchemaContext.Load(projectPath);
            if (projectSchema.SourceWarning is { } projectWarning) Console.Error.WriteLine(projectWarning);
            var entryCatalog = projectSchema.Catalog;
            if (verb == "project.visuals.install")
            {
                var result = await GalNet.Editor.Shared.Visuals.DefaultVisualInstaller.InstallAsync(projectPath, entryCatalog, projectSchema.Configurations, invocation.Has("--dry-run"));
                WriteJson(result);
                return result.Success ? 0 : 5;
            }
            if (verb == "project.apply")
            {
                var applied = await new ProjectApplyService(projectPath, entryCatalog, configurations: projectSchema.Configurations).ApplyAsync(invocation.Positionals[1], invocation.Has("--dry-run"));
                WriteJson(applied);
                return applied.Success ? 0 : 5;
            }
            if (verb == "project.build") return await BuildAsync(projectPath, args, projectSchema);
            if (verb == "project.export") return await ExportAsync(projectPath, args, projectSchema);
            if (verb == "project.export-directory") return await ExportDirectoryAsync(projectPath, args, projectSchema);
            var edits = new ProjectEditService(projectPath, entryCatalog, projectSchema.Configurations);
            if (verb is "project.rename" or "group.create" or "group.rename" or "group.delete")
            {
                IProjectEditCommand command = verb switch
                {
                    "project.rename" => new RenameProjectCommand(invocation.Get("--name")!),
                    "group.create" => new CreateNodeCommand(invocation.Get("--id") ?? Guid.NewGuid().ToString("N"), EditorNodeKind.LinearGroup,
                        invocation.Get("--name")!, Coordinate(invocation, "--x"), Coordinate(invocation, "--y")),
                    "group.rename" => new RenameNodeCommand(invocation.Get("--id")!, invocation.Get("--name")!),
                    _ => new DeleteNodeCommand(invocation.Get("--id")!, ForceReferences: invocation.Has("--force"))
                };
                var result = verb == "project.rename"
                    ? await edits.ExecuteAsync([command], invocation.Has("--dry-run"), verb)
                    : await edits.ExecuteGroupAsync(command, invocation.Has("--dry-run"));
                WriteJson(result);
                return result.Success ? 0 : 5;
            }
            switch (verb)
            {
                case "execute":
                    if (args.Length < 3) return Fail("execute requires a JSON file path or '-'.");
                    var json = args[2] == "-" ? await Console.In.ReadToEndAsync() : await File.ReadAllTextAsync(args[2]);
                    var result = await edits.ExecuteJsonAsync(json);
                    WriteJson(result);
                    return result.Success ? 0 : result.Diagnostics.Any(item => item.Code is "command.arguments" or "json.propertyDuplicate") ? 2 : 5;
                default: return Fail($"Unknown command '{args[0]}'.");
            }
        }
        catch (ArgumentException exception) { return Fail(exception.Message); }
        catch (JsonException exception) { return Fail($"Invalid JSON: {exception.Message}"); }
        catch (Exception exception) { return Fail(exception.Message, 1); }
    }

    private static async Task<int> ExportAsync(string projectPath, string[] args, ProjectSchemaContext schema)
    {
        if (!Directory.Exists(projectPath)) throw new DirectoryNotFoundException($"Project directory not found: {projectPath}");
        var outputIndex = Array.IndexOf(args, "--output");
        if (outputIndex >= 0 && outputIndex + 1 >= args.Length) return Fail("--output requires a directory path.");
        var outputDirectory = outputIndex >= 0
            ? Path.GetFullPath(args[outputIndex + 1])
            : Path.Combine(projectPath, "Output");
        var projectName = Path.GetFileName(Path.TrimEndingDirectorySeparator(projectPath));
        var resourceTypes = BuiltinResourceTypes.CreateCatalog();
        var galleryTypes = BuiltinGalleryTypes.CreateCatalog(resourceTypes);
        var result = await GamePackageExporter.ExportAsync(projectName, projectName, projectPath, outputDirectory, resourceTypes, galleryTypes, schema.Catalog, schema.Configurations);
        WriteJson(new ToolResult("project.export", result.Success, new ProjectExportReport(result.PackagePath),
            result.Success ? [] : [new("project.exportFailed", "error", result.Error ?? "Export failed.")]));
        return result.Success ? 0 : 5;
    }

    private static async Task<int> ExportDirectoryAsync(string projectPath, string[] args, ProjectSchemaContext schema)
    {
        if (!Directory.Exists(projectPath)) throw new DirectoryNotFoundException($"Project directory not found: {projectPath}");
        var outputIndex = Array.IndexOf(args, "--output");
        if (outputIndex < 0 || outputIndex + 1 >= args.Length) return Fail("project export-directory requires --output <new-directory>.");
        var outputDirectory = Path.GetFullPath(args[outputIndex + 1]);
        var projectName = Path.GetFileName(Path.TrimEndingDirectorySeparator(projectPath));
        var resourceTypes = BuiltinResourceTypes.CreateCatalog();
        var galleryTypes = BuiltinGalleryTypes.CreateCatalog(resourceTypes);
        var result = await GamePackageExporter.ExportDirectoryAsync(projectName, projectName, projectPath, outputDirectory,
            resourceTypes, galleryTypes, schema.Catalog, schema.Configurations);
        WriteJson(new ToolResult(_operationId, result.Success, result.Success ? new ProjectExportDirectoryReport(result.ContentDirectory!) : null,
            result.Success ? [] : [new("project.exportFailed", "error", result.Error ?? "Export failed.")]));
        return result.Success ? 0 : 5;
    }

    private static async Task<int> BuildAsync(string projectPath, string[] args, ProjectSchemaContext schema)
    {
        if (!Directory.Exists(projectPath)) throw new DirectoryNotFoundException($"Project directory not found: {projectPath}");
        var outputIndex = Array.IndexOf(args, "--output");
        if (outputIndex >= 0 && outputIndex + 1 >= args.Length) return Fail("--output requires a directory path.");
        var outputDirectory = outputIndex >= 0 ? Path.GetFullPath(args[outputIndex + 1]) : null;
        var result = await new ProjectContentBuilder(schema.Catalog, configurations: schema.Configurations).BuildAsync(projectPath, outputDirectory);
        WriteJson(new ToolResult("project.build", true, new ProjectBuildReport(result.OutputPath, result.CompiledGroupCount), result.Diagnostics));
        return 0;
    }

    private static ToolResult? RunQuery(string project, CliInvocation invocation)
    {
        var id = invocation.Definition.OperationId;
        if (id is not ("project.info" or "files" or "find" or "references" or "graph.show" or "graph.nodes" or "graph.edges" or "graph.node" or "group.list" or "group.show" or "group.entries" or "variables")) return null;
        var service = new ProjectQueryService(project);
        var offset = invocation.GetValue("--offset")?.GetInt32() ?? 0;
        int? limit = invocation.GetValue("--limit")?.GetInt32();
        var selector = new GroupSelector(invocation.Get("--id"), invocation.Get("--file"));
        return id switch
        {
            "project.info" => service.Info(),
            "files" => service.Files(new(invocation.Get("--root"), invocation.Get("--glob"), invocation.Get("--extension"), invocation.Get("--kind"), offset, limit)),
            "find" => service.Find(new(invocation.Positionals[1], invocation.Get("--kind"), invocation.Get("--group"), offset, limit)),
            "references" => service.References(invocation.Positionals[1], invocation.Get("--kind")!, offset, limit),
            "graph.show" or "graph.nodes" or "graph.edges" => service.Graph(id, type: invocation.Get("--type"), offset: offset, limit: limit),
            "graph.node" => service.Graph(id, id: invocation.Positionals[1]),
            "group.list" => service.Groups(offset, limit),
            "group.show" => service.Group(selector, entries: false),
            "group.entries" => service.Group(selector, entries: true, invocation.Get("--type"), invocation.Get("--entry-id"), offset, limit),
            "variables" => service.Variables(invocation.Get("--scope"), invocation.Get("--name"), offset, limit),
            _ => null
        };
    }

    private static double Coordinate(CliInvocation invocation, string key)
    {
        var text = invocation.Get(key);
        if (text is null) return 0;
        if (!double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var value) || !double.IsFinite(value))
            throw new ArgumentException($"{key} must be a finite number.");
        return value;
    }


    private static void WriteJson(object value)
    {
        if (value is ToolResult result)
        {
            Console.Out.WriteLine(JsonSerializer.Serialize(result, JsonOptions));
            return;
        }
        var data = JsonSerializer.SerializeToNode(value, JsonOptions);
        var success = true;
        var diagnostics = new List<ToolDiagnostic>();
        if (data is System.Text.Json.Nodes.JsonObject obj)
        {
            if (obj["success"] is { } status) success = status.GetValue<bool>();
            if (obj["diagnostics"] is System.Text.Json.Nodes.JsonArray entries)
            {
                foreach (var entry in entries)
                    if (entry is not null) diagnostics.Add(new ToolDiagnostic(
                        entry["code"]!.GetValue<string>(), entry["severity"]!.GetValue<string>().ToLowerInvariant(),
                        entry["message"]!.GetValue<string>(), entry["resource"]?.GetValue<string>()));
                obj.Remove("diagnostics");
            }
            obj.Remove("success");
        }
        Console.Out.WriteLine(JsonSerializer.Serialize(new ToolResult(_operationId, success, data, diagnostics), JsonOptions));
    }
    private static int Fail(string message, int code = 2)
    {
        Console.Out.WriteLine(JsonSerializer.Serialize(new ToolResult(_operationId, false, null,
            [new ToolDiagnostic(code == 2 ? "cli.arguments" : "cli.failed", "error", message)]), JsonOptions));
        return code;
    }
}
