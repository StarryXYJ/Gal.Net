using System.Runtime.Versioning;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Browser;
using GalNet.Media.LibVlc;
using GalNet.Sample.CrossPlatform;
using Microsoft.Extensions.DependencyInjection;

internal sealed partial class Program
{
    private static Task Main(string[] args)
    {
        var content = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "game"));
        ExtractEmbeddedContent(content);
        RemoveUnavailableGalleryUnlocks(content);
        var profileRoot = Path.Combine(Path.GetTempPath(), "GalNet.Sample.CrossPlatform.Browser", "profiles");
        App.ConfigurePlatformServices = services =>
            services.AddSingleton(new LibVlcFactory(new() { UseSystemLibraries = true }));
        App.PrepareLaunchAsync = cancellationToken =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!File.Exists(Path.Combine(content, "settings.json")))
                throw new DirectoryNotFoundException("Browser sample content is missing. Build GameTestCase/Output before starting the Browser project.");

            var profile = SampleCustomization.GetProfileDirectory(content, profileRoot);
            return Task.FromResult(new PlayerLaunchPaths(content, profile, Path.Combine(profile, "screenshots")));
        };

        return BuildAvaloniaApp()
            .WithDefaultFonts()
#if DEBUG
            .WithDeveloperTools()
#endif
            .StartBrowserAppAsync("out");
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>();

    private static void ExtractEmbeddedContent(string contentDirectory)
    {
        const string resourcePrefix = "GalNetBrowserContent";
        if (File.Exists(Path.Combine(contentDirectory, "settings.json")))
            return;

        var assembly = Assembly.GetExecutingAssembly();
        foreach (var resourceName in assembly.GetManifestResourceNames()
                     .Where(name => name.StartsWith(resourcePrefix, StringComparison.Ordinal))
                     .Order(StringComparer.Ordinal))
        {
            var relativePath = resourceName[resourcePrefix.Length..].Replace('\\', '/');
            var targetPath = Path.Combine(contentDirectory, relativePath.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(targetPath)!);

            using var source = assembly.GetManifestResourceStream(resourceName)
                ?? throw new InvalidOperationException($"Browser sample content resource '{resourceName}' is missing.");
            using var target = File.Create(targetPath);
            source.CopyTo(target);
        }
    }

    private static void RemoveUnavailableGalleryUnlocks(string contentDirectory)
    {
        var availableIds = new HashSet<int>();
        var assetsDirectory = Path.Combine(contentDirectory, "Assets");
        if (Directory.Exists(assetsDirectory))
        {
            foreach (var metadataPath in Directory.EnumerateFiles(assetsDirectory, "*.meta", SearchOption.AllDirectories))
            {
                using var metadata = JsonDocument.Parse(File.ReadAllText(metadataPath));
                if (metadata.RootElement.TryGetProperty("galleryUnlockId", out var unlockId) && unlockId.TryGetInt32(out var id))
                    availableIds.Add(id);
            }
        }

        var graphPath = Path.Combine(contentDirectory, "Graph", "graph.json");
        if (File.Exists(graphPath))
        {
            using var graph = JsonDocument.Parse(File.ReadAllText(graphPath));
            if (graph.RootElement.TryGetProperty("nodes", out var nodes))
            {
                foreach (var node in nodes.EnumerateArray())
                    if (node.TryGetProperty("metadata", out var metadata) &&
                        metadata.TryGetProperty("galleryUnlockId", out var unlockId) && unlockId.TryGetInt32(out var id))
                        availableIds.Add(id);
            }
        }

        var groupsDirectory = Path.Combine(contentDirectory, "Graph", "groups");
        if (!Directory.Exists(groupsDirectory)) return;
        foreach (var groupPath in Directory.EnumerateFiles(groupsDirectory, "*.galgroup", SearchOption.AllDirectories))
        {
            var group = JsonNode.Parse(File.ReadAllText(groupPath))?.AsObject();
            if (group?["entries"] is not JsonArray entries) continue;
            var unavailableUnlocks = entries.Where(entry =>
                entry?["typeId"]?.GetValue<string>() == "gallery.unlock" &&
                entry["arguments"]?["id"] is JsonValue idValue &&
                idValue.TryGetValue<int>(out var id) && !availableIds.Contains(id)).ToArray();
            if (unavailableUnlocks.Length == 0) continue;
            foreach (var entry in unavailableUnlocks) entries.Remove(entry);
            File.WriteAllText(groupPath, group.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        }
    }
}
