using System.Text.Json;
using GalNet.Assets;

namespace GalNet.Editor.Shared.Services;

/// <summary>Resolves an explicitly declared platform project in a copied application template.</summary>
public static class ApplicationTemplateProjects
{
    public static string Resolve(string templateDirectory, string runtimeIdentifier)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(runtimeIdentifier);
        var root = Path.GetFullPath(templateDirectory);
        FileSystemPaths.RequireNoLinks(root, "Application templates cannot use symbolic links.");
        var manifest = Path.Combine(root, "app-projects.json");
        FileSystemPaths.RequireNoLinks(manifest, "Application template mappings cannot use symbolic links.");
        if (!File.Exists(manifest)) throw new FileNotFoundException("Application template mapping is missing.", manifest);
        if (new FileInfo(manifest).Length > 1024 * 1024) throw new InvalidDataException("Application template mapping is too large.");
        using var document = JsonDocument.Parse(File.ReadAllBytes(manifest));
        var mapping = document.RootElement;
        if (mapping.ValueKind != JsonValueKind.Object || mapping.EnumerateObject().Count(x => x.Name == "schemaVersion") != 1
            || mapping.EnumerateObject().Count(x => x.Name == "projects") != 1
            || !mapping.TryGetProperty("schemaVersion", out var version) || version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var schema) || schema != 1
            || !mapping.TryGetProperty("projects", out var projects) || projects.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Invalid application template mapping.");
        var matches = projects.EnumerateObject().Where(x => x.Name == runtimeIdentifier).ToArray();
        if (matches.Length != 1 || matches[0].Value.ValueKind != JsonValueKind.String)
            throw new InvalidDataException($"The application template does not uniquely map '{runtimeIdentifier}'.");
        var relative = matches[0].Value.GetString()!;
        var project = FileSystemPaths.ResolveRelativeFile(root, relative);
        FileSystemPaths.RequireNoLinks(project, "Application template projects cannot use symbolic links.");
        if (!project.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase) || !File.Exists(project))
            throw new InvalidDataException($"The application template project for '{runtimeIdentifier}' is missing or invalid.");
        return project;
    }
}
