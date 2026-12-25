using Avalonia.Controls;
using Avalonia.Headless;
using GalNet.Assets;
using GalNet.Contracts.Builtins.Gallery;
using GalNet.Core.Assets;
using GalNet.Editor.Abstraction.Services;
using GalNet.Editor.Services;
using GalNet.Editor.Shared.Services;
using GalNet.Editor.ViewModels;
using GalNet.Editor.Views;
using GalNet.Storage.FileSystem;
using Microsoft.Extensions.DependencyInjection;

namespace GeneralTest.Editor;

public sealed partial class ProjectWorkspaceLifecycleTests
{
    [Test, Explicit("Runs a real self-contained SDK publish from the editor export flow.")]
    public async Task ApplicationExportPanelPublishesWithRealSdk()
    {
        var ui = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(EditorFormTestApplication).Assembly);
        await ui.Dispatch<bool>(async () =>
        {
            PrepareGroupTheme();
            var repo = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
            while (!File.Exists(Path.Combine(repo.FullName, "GalNet.slnx"))) repo = repo.Parent!;
            var taskRoot = Path.Combine(repo.FullName, "output", "gui-sdk-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(taskRoot);
            File.WriteAllText(Path.Combine(taskRoot, "Directory.Build.props"), "<Project />");
            using var services = Services();
            var projects = services.GetRequiredService<IProjectService>();
            var project = await projects.CreateAsync(Path.Combine(taskRoot, "Source"), "Content", new(),
                Path.Combine(AppContext.BaseDirectory, "DefaultContracts"));
            var template = Path.Combine(taskRoot, "template");
            Directory.CreateDirectory(Path.Combine(template, "Properties", "PublishProfiles"));
            File.WriteAllText(Path.Combine(template, "Properties", "PublishProfiles", "Desktop.pubxml"), "<Project />");
            File.WriteAllText(Path.Combine(template, "app-projects.json"), "{\"schemaVersion\":1,\"projects\":{\"win-x64\":\"Player.csproj\"}}");
            var references = string.Join("", Directory.GetFiles(Path.Combine(project.RootPath, "Contracts"), "*.dll")
                .Select(file => $"<Reference Include=\"{System.Security.SecurityElement.Escape(Path.GetFileNameWithoutExtension(file))}\"><HintPath>{System.Security.SecurityElement.Escape(file)}</HintPath></Reference>"));
            File.WriteAllText(Path.Combine(template, "Player.csproj"),
                $"<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework></PropertyGroup><ItemGroup>{references}</ItemGroup></Project>");
            File.WriteAllText(Path.Combine(template, "Program.cs"), "System.Console.WriteLine(\"GUI export smoke\");");
            var vm = project.Services.GetRequiredService<ExportPanelViewModel>();
            vm.OutputDirectory = Path.Combine(taskRoot, "export");
            vm.SelectedMode = vm.Modes.Single(option => option.Key == "application");
            vm.ApplicationDirectory = template;
            var window = new Window { Content = new ExportPanelView { DataContext = vm }, Width = 600, Height = 720 };
            window.Show(); window.UpdateLayout();
            try
            {
                var result = await vm.ExportAsync(CancellationToken.None);
                Assert.That(result.Success, Is.True, result.Error);
                using var zip = System.IO.Compression.ZipFile.OpenRead(result.PackagePath!);
                Assert.That(zip.GetEntry("pak/game.pak"), Is.Not.Null);
                Assert.That(zip.GetEntry("lib/Player.exe"), Is.Not.Null);
                Assert.That(Directory.GetDirectories(vm.OutputDirectory, ".game-content-*"), Is.Empty);
            }
            finally { window.Close(); await projects.CloseAsync(); }
            return true;
        }, CancellationToken.None);
    }

    private sealed class ApplicationExportRunner(string contracts, bool changeContract = false) : IBuildComposeProcessRunner
    {
        public Task<BuildProcessResult> RunAsync(string workingDirectory, IReadOnlyList<string> arguments,
            string stdoutLog, string stderrLog, CancellationToken cancellationToken)
        {
            if (arguments[0] == "--version") return Task.FromResult(new BuildProcessResult(0, "10.0.401", ""));
            if (arguments[0] == "publish")
            {
                var output = arguments[arguments.ToList().IndexOf("-o") + 1];
                Directory.CreateDirectory(output);
                foreach (var file in Directory.GetFiles(contracts, "*.dll")) File.Copy(file, Path.Combine(output, Path.GetFileName(file)));
                if (changeContract) File.AppendAllText(Path.Combine(output, "GalNet.Project.Contracts.dll"), "different build");
                File.Copy(Environment.ProcessPath!, Path.Combine(output, "Player.exe"));
                File.WriteAllText(Path.Combine(output, "coreclr.dll"), "test fixture");
                var repo = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
                while (repo is not null && !File.Exists(Path.Combine(repo.FullName, "GalNet.slnx"))) repo = repo.Parent;
                if (repo is null) throw new DirectoryNotFoundException("Cannot locate the repository's video profile.");
                var profiles = Path.Combine(output, "video-profiles", "win-x64");
                Directory.CreateDirectory(profiles);
                File.Copy(Path.Combine(repo.FullName, "src/Samples/GalNet.Sample.CrossPlatform/VideoProfiles/win-x64/extended.zip"),
                    Path.Combine(profiles, "extended.zip"));
            }
            return Task.FromResult(new BuildProcessResult(0, "", ""));
        }
    }

    private sealed class BlockingApplicationExportRunner : IBuildComposeProcessRunner
    {
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<BuildProcessResult> RunAsync(string workingDirectory, IReadOnlyList<string> arguments,
            string stdoutLog, string stderrLog, CancellationToken cancellationToken)
        {
            if (arguments[0] == "--version") return new(0, "10.0.401", "");
            if (arguments[0] == "publish")
            {
                Entered.SetResult();
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }
            return new(0, "", "");
        }
    }

    [Test]
    public async Task ApplicationBuildAllowsProjectCloseAndCleansUpAfterCancellation()
    {
        var ui = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(EditorFormTestApplication).Assembly);
        await ui.Dispatch<bool>(async () =>
        {
            PrepareGroupTheme();
            using var services = Services();
            var projects = services.GetRequiredService<IProjectService>();
            await projects.CreateAsync(Path.Combine(_root, "Source"), "Content", new(),
                Path.Combine(AppContext.BaseDirectory, "DefaultContracts"));
            var template = Path.Combine(_root, "template");
            Directory.CreateDirectory(Path.Combine(template, "Properties", "PublishProfiles"));
            File.WriteAllText(Path.Combine(template, "Player.csproj"), "<Project />");
            File.WriteAllText(Path.Combine(template, "Properties", "PublishProfiles", "Desktop.pubxml"), "<Project />");
            File.WriteAllText(Path.Combine(template, "app-projects.json"), "{\"schemaVersion\":1,\"projects\":{\"win-x64\":\"Player.csproj\"}}");
            var runner = new BlockingApplicationExportRunner();
            var exporter = new GameExportService(projects, services.GetRequiredService<IResourceTypeCatalog>(),
                services.GetRequiredService<IGalleryTypeCatalog>(), runner);
            var vm = new ExportPanelViewModel(projects, services.GetRequiredService<IFileDialogService>(), exporter,
                services.GetRequiredService<IEditorLocalizationService>());
            vm.OutputDirectory = Path.Combine(_root, "export");
            vm.SelectedMode = vm.Modes.Single(option => option.Key == "application");
            vm.ApplicationDirectory = template;
            var expectedOutput = vm.PackagePath;
            using var cancellation = new CancellationTokenSource();
            var operation = vm.ExportAsync(cancellation.Token);
            try
            {
                await runner.Entered.Task.WaitAsync(TimeSpan.FromSeconds(15));
                await projects.CloseAsync().WaitAsync(TimeSpan.FromSeconds(5));
                cancellation.Cancel();
                var result = await operation.WaitAsync(TimeSpan.FromSeconds(10));
                Assert.That(result.Success, Is.False);
                Assert.That(File.Exists(expectedOutput), Is.False);
                Assert.That(Directory.GetDirectories(vm.OutputDirectory, ".game-content-*"), Is.Empty);
                Assert.That(Directory.GetDirectories(vm.OutputDirectory, ".build-compose-*"), Is.Empty);
            }
            finally { cancellation.Cancel(); if (projects.Current is not null) await projects.CloseAsync(); }
            return true;
        }, CancellationToken.None);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task ApplicationExportPanelComposesSavedProjectWithPublishedApplication(bool explicitContract)
    {
        var ui = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(EditorFormTestApplication).Assembly);
        await ui.Dispatch<bool>(async () =>
        {
            PrepareGroupTheme();
            using var services = Services();
            var projects = services.GetRequiredService<IProjectService>();
            var project = await projects.CreateAsync(Path.Combine(_root, "Source"), "Content", new(),
                Path.Combine(AppContext.BaseDirectory, "DefaultContracts"));
            if (explicitContract)
                File.WriteAllText(Path.Combine(project.RootPath, ProjectContractSource.ReferenceFileName),
                    """{"schemaVersion":1,"contract":"Contracts/GalNet.Project.Contracts.dll"}""");
            var template = Path.Combine(_root, "template");
            Directory.CreateDirectory(Path.Combine(template, "Properties", "PublishProfiles"));
            File.WriteAllText(Path.Combine(template, "Player.csproj"), "<Project />");
            File.WriteAllText(Path.Combine(template, "Properties", "PublishProfiles", "Desktop.pubxml"), "<Project />");
            File.WriteAllText(Path.Combine(template, "app-projects.json"), "{\"schemaVersion\":1,\"projects\":{\"win-x64\":\"Player.csproj\"}}");
            var exporter = new GameExportService(projects, services.GetRequiredService<IResourceTypeCatalog>(),
                services.GetRequiredService<IGalleryTypeCatalog>(), new ApplicationExportRunner(Path.Combine(project.RootPath, "Contracts"), changeContract: true));
            var vm = new ExportPanelViewModel(projects, services.GetRequiredService<IFileDialogService>(), exporter,
                services.GetRequiredService<IEditorLocalizationService>());
            vm.OutputDirectory = Path.Combine(_root, "export");
            vm.SelectedMode = vm.Modes.Single(option => option.Key == "application");
            vm.ApplicationDirectory = template;
            try
            {
                var result = await vm.ExportAsync(CancellationToken.None);
                Assert.That(result.Success, Is.True, result.Error);
                Assert.That(File.Exists(result.PackagePath), Is.True);
                Assert.That(Directory.GetDirectories(vm.OutputDirectory, ".game-content-*"), Is.Empty);
                using var zip = System.IO.Compression.ZipFile.OpenRead(result.PackagePath!);
                Assert.That(zip.GetEntry("pak/game.pak"), Is.Not.Null);
                Assert.That(zip.GetEntry("lib/Player.exe"), Is.Not.Null);
            }
            finally { await projects.CloseAsync(); }
            return true;
        }, CancellationToken.None);
    }

    [Test]
    public async Task ApplicationExportPanelValidatesRequiredInputsAndSelectsPlatform()
    {
        var ui = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(EditorFormTestApplication).Assembly);
        await ui.Dispatch<bool>(async () =>
        {
            PrepareGroupTheme();
            using var services = Services();
            var projects = services.GetRequiredService<IProjectService>();
            var project = await projects.CreateAsync(Path.Combine(_root, "Source"), "Content", new(),
                Path.Combine(AppContext.BaseDirectory, "DefaultContracts"));
            var vm = project.Services.GetRequiredService<ExportPanelViewModel>();
            vm.OutputDirectory = Path.Combine(_root, "export");
            vm.SelectedMode = vm.Modes.Single(option => option.Key == "application");
            var view = new ExportPanelView { DataContext = vm };
            var window = new Window { Content = view, Width = 600, Height = 720 };
            window.Show(); window.UpdateLayout();
            try
            {
                Assert.That(vm.IsApplicationMode, Is.True);
                Assert.That(vm.PackagePath, Does.EndWith(".zip"));
                var template = Path.Combine(_root, "template");
                Directory.CreateDirectory(template);
                File.WriteAllText(Path.Combine(template, "Renamed.Desktop.csproj"), "<Project />");
                File.WriteAllText(Path.Combine(template, "Renamed.Android.csproj"), "<Project />");
                File.WriteAllText(Path.Combine(template, "app-projects.json"), "{\"schemaVersion\":1,\"projects\":{\"win-x64\":\"Renamed.Desktop.csproj\",\"linux-x64\":\"Renamed.Desktop.csproj\",\"android-arm64\":\"Renamed.Android.csproj\"}}");
                vm.ApplicationDirectory = template;
                Assert.That(vm.ApplicationEntryPoint, Is.EqualTo("Renamed.Desktop.exe"));
                vm.RuntimeIdentifier = "linux-x64";
                Assert.That(vm.IsLinux, Is.True);
                Assert.That(vm.PackagePath, Does.EndWith(".tar.gz"));
                Assert.That(vm.ApplicationEntryPoint, Is.EqualTo("Renamed.Desktop"));
                vm.RuntimeIdentifier = "android-arm64";
                Assert.That(vm.IsAndroid, Is.True);
                Assert.That(vm.PackagePath, Does.EndWith(".apk"));
                Assert.That(vm.Compilations, Is.EqualTo(new[] { "IL", "MonoAOT", "AOT" }));
                Assert.That(vm.ApplicationEntryPoint, Is.EqualTo("Renamed.Android"));
                vm.ApplicationEntryPoint = "custom-player";
                vm.RuntimeIdentifier = "win-x64";
                Assert.That(vm.ApplicationEntryPoint, Is.EqualTo("custom-player"));
                vm.ApplicationDirectory = "";
                var result = await vm.ExportAsync(CancellationToken.None);
                Assert.That(result.Success, Is.False);
                Assert.That(vm.IsExporting, Is.False);
            }
            finally { window.Close(); await projects.CloseAsync(); }
            return true;
        }, CancellationToken.None);
    }

    [Test]
    public async Task ApplicationExportReleasesCaptureAndRemovesContentAfterBuildFailure()
    {
        var ui = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(EditorFormTestApplication).Assembly);
        await ui.Dispatch<bool>(async () =>
        {
            PrepareGroupTheme();
            using var services = Services();
            var projects = services.GetRequiredService<IProjectService>();
            var project = await projects.CreateAsync(Path.Combine(_root, "Source"), "Content", new(),
                Path.Combine(AppContext.BaseDirectory, "DefaultContracts"));
            var vm = project.Services.GetRequiredService<ExportPanelViewModel>();
            var template = Path.Combine(_root, "template");
            Directory.CreateDirectory(template);
            File.WriteAllText(Path.Combine(template, "Player.csproj"), "<Project />");
            File.WriteAllText(Path.Combine(template, "app-projects.json"), "{\"schemaVersion\":1,\"projects\":{\"win-x64\":\"Player.csproj\"}}");
            vm.OutputDirectory = Path.Combine(_root, "exports");
            vm.SelectedMode = vm.Modes.Single(option => option.Key == "application");
            vm.ApplicationDirectory = template;
            try
            {
                var failed = await vm.ExportAsync(CancellationToken.None);
                Assert.That(failed.Success, Is.False);
                Assert.That(!Directory.Exists(vm.OutputDirectory) || Directory.GetDirectories(vm.OutputDirectory, ".game-content-*").Length == 0, Is.True);
                vm.SelectedMode = vm.Modes.Single(option => option.Key == "directory");
                var content = await vm.ExportAsync(CancellationToken.None);
                Assert.That(content.Success, Is.True, content.Error);
            }
            finally { await projects.CloseAsync(); }
            return true;
        }, CancellationToken.None);
    }

    [TestCase("package")]
    [TestCase("directory")]
    public async Task ContentExportMountedPanelOffersOnlyContentAndExportsOutsideRepository(string mode)
    {
        var ui = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(EditorFormTestApplication).Assembly);
        await ui.Dispatch<bool>(async () =>
        {
            PrepareGroupTheme();
            using var services = Services();
            var projects = services.GetRequiredService<IProjectService>();
            var project = await projects.CreateAsync(Path.Combine(_root, "Source"), "Content", new(),
                Path.Combine(AppContext.BaseDirectory, "DefaultContracts"));
            var vm = project.Services.GetRequiredService<ExportPanelViewModel>();
            vm.OutputDirectory = Path.Combine(_root, "export with spaces");
            vm.SelectedMode = vm.Modes.Single(option => option.Key == mode);
            var view = new ExportPanelView { DataContext = vm };
            var window = new Window { Content = view, Width = 560, Height = 420 };
            window.Show(); window.UpdateLayout();
            try
            {
                Assert.That(vm.Modes.Select(option => option.Key), Is.EqualTo(new[] { "package", "directory", "application" }));
                var selector = view.FindControl<ComboBox>("ExportModeSelector")!;
                Assert.That(selector.SelectedItem, Is.EqualTo(vm.SelectedMode));
                Assert.That(view.FindControl<TextBox>("ExportOutputInput")!.Text, Is.EqualTo(vm.OutputDirectory));
                var result = await vm.ExportAsync(CancellationToken.None);
                Assert.That(result.Success, Is.True, result.Error);
                Assert.That(result.PackagePath, Is.EqualTo(vm.PackagePath));
                Assert.That(vm.IsExporting, Is.False);
                var installation = await GameInstallation.OpenAsync(result.PackagePath!);
                var packed = PackedGameDocuments.ReadGame(File.ReadAllBytes(Path.Combine(installation.RootDirectory, "game.pak")));
                Assert.That(packed.Manifest.ProjectId, Is.EqualTo(project.Id));
                Assert.That(packed.Installation.Version, Is.EqualTo(4));
                if (mode == "directory")
                {
                    var before = File.ReadAllBytes(Path.Combine(vm.PackagePath, "game.pak"));
                    var repeated = await vm.ExportAsync(CancellationToken.None);
                    Assert.That(repeated.Success, Is.False);
                    Assert.That(File.ReadAllBytes(Path.Combine(vm.PackagePath, "game.pak")), Is.EqualTo(before));
                }
            }
            finally { window.Close(); await projects.CloseAsync(); }
            return true;
        }, CancellationToken.None);
    }
}
