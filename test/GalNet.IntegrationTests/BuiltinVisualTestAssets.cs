using GalNet.Editor.Shared.Visuals;

namespace GalNet.IntegrationTests;

internal static class BuiltinVisualTestAssets
{
    public static void Install(string projectDirectory)
    {
        foreach (var (relativePath, bytes) in DefaultVisualTemplate.Prepare(new()).Files)
        {
            var path = Path.Combine(projectDirectory, relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, bytes);
        }
    }
}
