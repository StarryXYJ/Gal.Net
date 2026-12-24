using System.Diagnostics;
using System.Text.Json;

namespace GeneralTest.Architecture;

public sealed class Live2DTemplatePackagingTests
{
    [TestCase(false)]
    [TestCase(true)]
    public void BuildSwitchControlsBackendReferenceAndCoreCopy(bool enabled)
    {
        var root = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (!File.Exists(Path.Combine(root.FullName, "GalNet.slnx"))) root = root.Parent!;
        foreach (var project in new[]
        {
            "src/Samples/GalNet.Sample.CrossPlatform/GalNet.Sample.CrossPlatform/GalNet.Sample.CrossPlatform.csproj",
            "Templates/GameApp/src/GameApp/GalNet.GameApp/GalNet.GameApp/GalNet.GameApp.csproj"
        })
        {
            var start = new ProcessStartInfo("dotnet") { WorkingDirectory = root.FullName, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
            foreach (var argument in new[] { "msbuild", project, "-nologo", "-getItem:ProjectReference,PackageReference,Content", "-p:GalNetPackageVersion=1.0.0", "-p:EnableLive2D=" + enabled.ToString().ToLowerInvariant(), "-p:Live2DCorePath=" + Path.Combine(root.FullName, "missing-test-core.dll") })
                start.ArgumentList.Add(argument);
            using var process = Process.Start(start)!;
            var output = process.StandardOutput.ReadToEnd(); var error = process.StandardError.ReadToEnd();
            Assert.That(process.WaitForExit(30000), Is.True);
            Assert.That(process.ExitCode, Is.Zero, error);
            using var json = JsonDocument.Parse(output);
            var items = json.RootElement.GetProperty("Items").EnumerateObject().SelectMany(group => group.Value.EnumerateArray()).ToArray();
            Assert.That(items.Any(item => item.GetProperty("Identity").GetString()!.Contains("GalNet.Live2D.CSharp", StringComparison.OrdinalIgnoreCase)), Is.EqualTo(enabled), project);
            Assert.That(items.Any(item => item.TryGetProperty("Link", out var link) && link.GetString() == "live2d/Live2DCubismCore.dll"), Is.EqualTo(enabled), project);
        }
    }
}
