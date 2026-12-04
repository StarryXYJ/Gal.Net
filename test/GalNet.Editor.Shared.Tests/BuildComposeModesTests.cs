using GalNet.Editor.Shared.Services;
using GalNet.Storage.FileSystem;
using System.IO.Compression;
using System.Text.Json;

namespace GeneralTest.Editor.Shared;

public sealed class BuildComposeModesTests
{
    [Test]
    public async Task PreparedWindowsDirectoryPreservesLayoutAndRejectsExistingDestination()
    {
        var repo = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (!File.Exists(Path.Combine(repo.FullName, "GalNet.slnx"))) repo = repo.Parent!;
        var root = Path.Combine(repo.FullName, "output", "build-compose-mode-tests", Guid.NewGuid().ToString("N"));
        var publish = Path.Combine(root, "publish");
        Directory.CreateDirectory(Path.Combine(publish, "contracts"));
        try
        {
            File.WriteAllText(Path.Combine(publish, "Player.exe"), "native fixture");
            foreach (var name in new[] { "GalNet.Core.dll", "GalNet.Contracts.Builtins.dll", "GalNet.Project.Contracts.dll" })
                File.WriteAllText(Path.Combine(publish, "contracts", name), name);
            var runtime = Path.Combine(root, "runtime");
            var options = new PublishedApplicationOptions("win-x64", "Player.exe", "1.0.0", NativeAot: true);
            await GameDistributionComposer.PreparePublishedRuntimeDirectoryAsync(publish, runtime, options);
            Assert.That(File.Exists(Path.Combine(runtime, "docs/release-manifest.json")), Is.True);
            Assert.That(File.Exists(Path.Combine(runtime, "lib/Player.exe")), Is.True);
            Assert.That(File.Exists(Path.Combine(publish, "Player.exe")), Is.True);
            Assert.ThrowsAsync<IOException>(() => GameDistributionComposer.PreparePublishedRuntimeDirectoryAsync(publish, runtime, options));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Test]
    public async Task NativeAotRuntimeRetainsCompilerContractsWithoutCoreClr()
    {
        var repo = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (!File.Exists(Path.Combine(repo.FullName, "GalNet.slnx"))) repo = repo.Parent!;
        var root = Path.Combine(repo.FullName, "output", "build-compose-mode-tests", Guid.NewGuid().ToString("N"));
        var publish = Path.Combine(root, "publish");
        Directory.CreateDirectory(Path.Combine(publish, "contracts"));
        try
        {
            File.WriteAllText(Path.Combine(publish, "Player.exe"), "native fixture");
            foreach (var name in new[] { "GalNet.Core.dll", "GalNet.Contracts.Builtins.dll", "GalNet.Project.Contracts.dll" })
                File.WriteAllText(Path.Combine(publish, "contracts", name), name);
            var archive = Path.Combine(root, "runtime.zip");
            await GameDistributionComposer.PreparePublishedRuntimeAsync(publish, archive,
                new("win-x64", "Player.exe", "1.0.0", NativeAot: true));
            using var zip = ZipFile.OpenRead(archive);
            using var manifest = JsonDocument.Parse(zip.GetEntry("docs/release-manifest.json")!.Open());
            using var layout = JsonDocument.Parse(zip.GetEntry("docs/application-layout.json")!.Open());
            Assert.That(manifest.RootElement.GetProperty("nativeAot").GetBoolean(), Is.True);
            Assert.That(layout.RootElement.GetProperty("contractsDirectory").GetString(), Is.EqualTo("lib/contracts"));
            Assert.That(zip.GetEntry("lib/contracts/GalNet.Core.dll"), Is.Not.Null);
            Assert.That(zip.GetEntry("lib/coreclr.dll"), Is.Null);
            File.Delete(Path.Combine(publish, "contracts", "GalNet.Project.Contracts.dll"));
            Assert.ThrowsAsync<InvalidDataException>(() => GameDistributionComposer.PreparePublishedRuntimeAsync(publish,
                Path.Combine(root, "incomplete.zip"), new("win-x64", "Player.exe", "1.0.0", NativeAot: true)));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private sealed class Runner : IBuildComposeProcessRunner
    {
        public List<IReadOnlyList<string>> Calls { get; } = [];
        public Task<BuildProcessResult> RunAsync(string workingDirectory, IReadOnlyList<string> arguments,
            string stdoutLog, string stderrLog, CancellationToken cancellationToken)
        {
            Calls.Add(arguments);
            return Task.FromResult(arguments[0] switch
            {
                "--version" => new BuildProcessResult(0, "10.0.401", ""),
                "restore" => new BuildProcessResult(0, "", ""),
                _ => new BuildProcessResult(23, "", "intentional publish failure")
            });
        }
    }

    [Test]
    public async Task TemplateDirectorySelectsTargetProjectAndRejectsOutputInsideTemplate()
    {
        var repo = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (!File.Exists(Path.Combine(repo.FullName, "GalNet.slnx"))) repo = repo.Parent!;
        var root = Path.Combine(repo.FullName, "output", "build-compose-mode-tests", Guid.NewGuid().ToString("N"));
        var template = Path.Combine(root, "template");
        var project = Path.Combine(template, "desktop", "Player.csproj");
        Directory.CreateDirectory(Path.GetDirectoryName(project)!);
        try
        {
            File.WriteAllText(project, "<Project />");
            File.WriteAllText(Path.Combine(template, "app-projects.json"), "{\"schemaVersion\":1,\"projects\":{\"win-x64\":\"desktop/Player.csproj\"}}");
            var content = Path.Combine(root, "game.galpak");
            File.WriteAllText(content, "fixture");
            var runner = new Runner();
            var request = new BuildComposeRequest(template, content, Path.Combine(root, "game.zip"), "win-x64", "Player.exe", "1.0.0");
            var result = await new BuildComposeService(runner).BuildAsync(request);
            Assert.That(result.Success, Is.False);
            Assert.That(runner.Calls[1], Does.Contain(project));
            Assert.That(runner.Calls[2], Does.Contain(project));
            Assert.ThrowsAsync<InvalidDataException>(() => new BuildComposeService(new Runner()).BuildAsync(request with { Output = Path.Combine(template, "game.zip") }));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [TestCase("IL", "false", "false", "false")]
    [TestCase("R2R", "false", "true", "false")]
    [TestCase("AOT", "true", "false", "true")]
    public async Task SelectedModeAndCustomPropertiesReachRestoreAndPublish(string mode, string aot, string r2r, string trimmed)
    {
        var repo = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (!File.Exists(Path.Combine(repo.FullName, "GalNet.slnx"))) repo = repo.Parent!;
        var root = Path.Combine(repo.FullName, "output", "build-compose-mode-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var project = Path.Combine(root, "Player.csproj");
            var content = Path.Combine(root, "game.galpak");
            File.WriteAllText(project, "<Project />");
            File.WriteAllText(content, "fixture");
            var runner = new Runner();
            var request = new BuildComposeRequest(project, content, Path.Combine(root, "game.zip"), "win-x64", "Player.exe", "1.0.0",
                Compilation: mode, MsBuildProperties: "{\"ContinuousIntegrationBuild\":true,\"Example\":\"value;with$symbols\"}");
            var result = await new BuildComposeService(runner).BuildAsync(request);
            Assert.That(result.Success, Is.False);
            Assert.That(runner.Calls, Has.Count.EqualTo(3));
            foreach (var args in runner.Calls.Skip(1))
            {
                Assert.That(args, Does.Contain("-p:PublishAot=" + aot));
                Assert.That(args, Does.Contain("-p:PublishReadyToRun=" + r2r));
                Assert.That(args, Does.Contain("-p:PublishTrimmed=" + trimmed));
                Assert.That(args, Does.Contain("-p:ContinuousIntegrationBuild=true"));
                Assert.That(args, Does.Contain("-p:Example=value%3Bwith%24symbols"));
            }
            Assert.That(runner.Calls[2], Does.Contain("-p:EnableLaunchArguments=true"));
            if (mode == "AOT")
            {
                Assert.That(runner.Calls[2], Does.Contain("-p:GalNetEmitAotContracts=true"));
                Assert.That(runner.Calls[2], Does.Contain("-p:IlcTreatWarningsAsErrors=true"));
            }
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
