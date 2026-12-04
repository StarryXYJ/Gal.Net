using GalNet.Assets;
using System.Diagnostics;
using System.Runtime.InteropServices;
using GalNet.Editor.Abstraction.Commands;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text.Json;
using GalNet.Core.Serialization;
using GalNet.Editor.Abstraction.Services;
using GalNet.Storage.FileSystem;

namespace GalNet.Editor.Shared.Services;

/// <summary>Snapshots only a contract's managed dependency closure for project creation.</summary>
public sealed class ProjectContractSource : IDisposable
{
    public const string ReferenceFileName = "project-contract.json";

    private static readonly HashSet<string> PlatformAssemblyNames = GetPlatformAssemblyNames();
    internal static bool IsPlatformAssembly(string name) => PlatformAssemblyNames.Contains(name);

    private static HashSet<string> GetPlatformAssemblyNames()
    {
        // In self-contained deployments the runtime and app assemblies share a directory.
        // The runtime pack's deps entry identifies framework files without excluding app dependencies.
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var depsFiles = ((string?)AppContext.GetData("APP_CONTEXT_DEPS_FILES") ?? "")
            .Split(';', StringSplitOptions.RemoveEmptyEntries);
        foreach (var path in depsFiles)
        {
            using var deps = JsonDocument.Parse(File.ReadAllBytes(path));
            foreach (var target in deps.RootElement.GetProperty("targets").EnumerateObject())
                foreach (var library in target.Value.EnumerateObject())
                    if (library.Name.StartsWith("runtimepack.Microsoft.NETCore.App.Runtime.", StringComparison.Ordinal)
                        && library.Value.TryGetProperty("runtime", out var runtime))
                        foreach (var asset in runtime.EnumerateObject())
                            if (asset.Name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                                names.Add(Path.GetFileNameWithoutExtension(asset.Name));
        }
        if (names.Count != 0) return names;

        return ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Where(path => Path.GetDirectoryName(path) == Path.GetDirectoryName(typeof(object).Assembly.Location))
            .Select(path => Path.GetFileNameWithoutExtension(path)).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    private ProjectContractSource(string directoryPath) => DirectoryPath = directoryPath;
    public string DirectoryPath { get; }

    public static string RequireApplication(string executable)
    {
        var path = Path.GetFullPath(executable.Trim());
        if (!File.Exists(path))
            throw new EditorOperationException("project.applicationInvalid", "Select an existing game application.");
        var root = ApplicationPackageLayout.FindApplicationRoot(Path.GetDirectoryName(path)!);
        if (!File.Exists(Path.Combine(root, ApplicationPackageLayout.FileName)))
            throw new EditorOperationException("project.applicationInvalid", "Select an existing game application executable.");
        var layout = ApplicationPackageLayout.Read(root);
        var declaredEntryPoint = Path.GetFullPath(Path.Combine(root, layout.EntryPoint));
        var comparison = layout.RuntimeIdentifier.StartsWith("win-", StringComparison.Ordinal)
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
        if (!string.Equals(declaredEntryPoint, path, comparison))
            throw new EditorOperationException("project.applicationInvalid", "The selected application does not match its package layout.");
        return path;
    }

    public static string FindForApplication(string application)
    {
        var selected = Path.GetFullPath(application);
        if (Directory.Exists(selected) && File.Exists(Path.Combine(selected, ApplicationPackageLayout.FileName)))
        {
            var packaged = ApplicationPackageLayout.Read(selected);
            var packagedContracts = FileSystemPaths.ResolveRelativeFile(selected, packaged.ContractsDirectory);
            if (!File.Exists(Path.Combine(packagedContracts, ProjectSchemaContext.AssemblyFileName)))
                throw new EditorOperationException("project.applicationContractMissing", "The application layout declares a missing project contract.");
            return packagedContracts;
        }
        if (Directory.Exists(selected) || selected.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
        {
            var project = Directory.Exists(selected)
                ? ApplicationTemplateProjects.Resolve(selected, RuntimeInformation.RuntimeIdentifier)
                : selected;
            if (!File.Exists(project))
                throw new EditorOperationException("project.applicationContractMissing", "The application project was not found.");
            var start = new ProcessStartInfo("dotnet") { UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = Path.GetDirectoryName(project)! };
            foreach (var argument in new[] { "msbuild", project, "-getProperty:TargetDir", "-p:Configuration=Debug", "-nologo" })
                start.ArgumentList.Add(argument);
            using var process = Process.Start(start) ?? throw new IOException("Could not start the .NET SDK.");
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(30000))
            {
                process.Kill(entireProcessTree: true);
                throw new IOException("Timed out resolving the application project output.");
            }
            var directory = output.GetAwaiter().GetResult().Trim();
            _ = error.GetAwaiter().GetResult();
            if (process.ExitCode != 0 || !Path.IsPathFullyQualified(directory) ||
                !File.Exists(Path.Combine(directory, ProjectSchemaContext.AssemblyFileName)))
                throw new EditorOperationException("project.applicationContractMissing", "The application project has no built contract.");
            return directory;
        }
        var executable = RequireApplication(selected);
        var root = ApplicationPackageLayout.FindApplicationRoot(Path.GetDirectoryName(executable)!);
        var layout = ApplicationPackageLayout.Read(root);
        var contracts = Path.Combine(root, layout.ContractsDirectory);
        if (!File.Exists(Path.Combine(contracts, ProjectSchemaContext.AssemblyFileName)))
            throw new EditorOperationException("project.applicationContractMissing", "The application layout declares a missing project contract.");
        return contracts;
    }

    public static bool HasExplicitContract(string projectDirectory)
    {
        var reader = new ProjectRawReader(projectDirectory);
        var path = reader.Resolve(ReferenceFileName);
        if (!File.Exists(path)) return false;
        var reference = JsonSerializer.Deserialize<ProjectContractReference>(File.ReadAllBytes(path), new JsonSerializerOptions(JsonSerializerDefaults.Web))
            ?? throw new InvalidDataException("Project contract reference is empty.");
        if (reference.SchemaVersion != 1) throw new InvalidDataException("Unknown project contract reference version.");
        return !string.IsNullOrWhiteSpace(reference.Contract);
    }

    /// <summary>Resolves an explicit contract before consulting a packaged application.</summary>
    public static (string Directory, string? Warning) Resolve(string projectDirectory, string? explicitContract,
        string? application, string defaultDirectory)
    {
        var root = Path.GetFullPath(projectDirectory);
        if (!string.IsNullOrWhiteSpace(explicitContract))
        {
            var selected = Path.GetFullPath(explicitContract, root);
            if (Directory.Exists(selected)) return (selected, null);
            if (!string.Equals(Path.GetFileName(selected), ProjectSchemaContext.AssemblyFileName, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException($"Select {ProjectSchemaContext.AssemblyFileName} or its directory.");
            if (!File.Exists(selected)) throw new FileNotFoundException("The selected project contract was not found.", selected);
            return (Path.GetDirectoryName(selected)!, null);
        }
        if (!string.IsNullOrWhiteSpace(application))
        {
            var selected = Path.GetFullPath(application, root);
            try { return (FindForApplication(selected), null); }
            catch (EditorOperationException error)
            {
                return (Path.GetFullPath(defaultDirectory), $"Application contract unavailable; using default contract: {error.Message}");
            }
            catch (Exception error) when (error is IOException or InvalidDataException or JsonException or System.ComponentModel.Win32Exception)
            {
                return (Path.GetFullPath(defaultDirectory), $"Application contract unavailable; using default contract: {error.Message}");
            }
        }
        return (Path.GetFullPath(defaultDirectory), null);
    }

    public static ProjectContractSource Prepare(string sourceDirectory)
    {
        var files = ReadClosure(sourceDirectory);
        var snapshot = new ProjectContractSource(Path.Combine(Path.GetTempPath(), "GalNet-contracts-" + Guid.NewGuid().ToString("N")));
        try
        {
            Directory.CreateDirectory(snapshot.DirectoryPath);
            foreach (var (name, bytes) in files) File.WriteAllBytes(Path.Combine(snapshot.DirectoryPath, name), bytes);
            using var validated = ProjectSchemaContext.LoadContractsDirectory(snapshot.DirectoryPath);
            return snapshot;
        }
        catch
        {
            snapshot.Dispose();
            throw;
        }
    }

    internal static List<GalpakFileEntry> ReadIdentity(string sourceDirectory) => ReadClosure(sourceDirectory)
        .OrderBy(file => file.Key, StringComparer.Ordinal)
        .Select(file => new GalpakFileEntry(file.Key, Convert.ToHexStringLower(SHA256.HashData(file.Value)), file.Value.LongLength)).ToList();

    private static Dictionary<string, byte[]> ReadClosure(string sourceDirectory)
    {
        var reader = new ProjectRawReader(sourceDirectory);
        var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        ReadAssembly(ProjectSchemaContext.AssemblyFileName);
        return files;

        void ReadAssembly(string fileName)
        {
            if (fileName != Path.GetFileName(fileName))
                throw new InvalidDataException($"Invalid contract dependency name '{fileName}'.");
            if (files.ContainsKey(fileName)) return;
            var bytes = File.ReadAllBytes(reader.Resolve(fileName));
            files.Add(fileName, bytes);
            using var stream = new MemoryStream(bytes, writable: false);
            using var pe = new PEReader(stream);
            var metadata = pe.GetMetadataReader();
            foreach (var handle in metadata.AssemblyReferences)
            {
                var name = metadata.GetString(metadata.GetAssemblyReference(handle).Name);
                if (!PlatformAssemblyNames.Contains(name)) ReadAssembly(name + ".dll");
            }
        }
    }

    public void Dispose()
    {
        if (Directory.Exists(DirectoryPath)) Directory.Delete(DirectoryPath, recursive: true);
    }
}
