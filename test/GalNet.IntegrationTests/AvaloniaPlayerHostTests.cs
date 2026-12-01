using GamePageViewModel = GalNet.Sample.CrossPlatform.ViewModels.GamePageViewModel;
using TitlePageViewModel = GalNet.Sample.CrossPlatform.ViewModels.TitlePageViewModel;
using System.Globalization;
using Avalonia.Controls;
using Avalonia.Headless;
using DynamicLocalization.Core;
using DynamicLocalization.Core.Providers;
using GalNet.Avalonia.GameHost;
using GalNet.Avalonia.GameHost.Presentation;
using GalNet.Avalonia.GameHost.ViewModels;
using GalNet.Avalonia.GameHost.Views;
using PlayerView = GalNet.Sample.CrossPlatform.Views.PlayerView;
using GalNet.Avalonia.GameView.Composition;
using GalNet.Avalonia.GameView.MarkupExtensions;
using GalNet.Avalonia.GameView.Navigation;
using GalNet.Avalonia.GameView.Page;
using GalNet.Avalonia.GameView.Services;
using GalNet.Avalonia.GameView.ViewModels;
using GalNet.Avalonia.Themes;
using GalNet.Contracts.Builtins.Assets;
using GalNet.Contracts.Builtins.Gallery;
using GalNet.Media.LibVlc;
using GalNet.Presentation.Abstractions.Application;
using Microsoft.Extensions.DependencyInjection;
using Avalonia.Threading;

namespace GeneralTest.Presentation;

[NonParallelizable]
public sealed class AvaloniaPlayerHostTests
{
    private string _root = null!;

    [SetUp]
    public void Setup()
    {
        _root = Path.Combine(Path.GetTempPath(), "galnet-host-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(_root, "content", "Graph"));
        File.WriteAllText(Path.Combine(_root, "content", "Graph", "graph.json"),
            """{"version":2,"name":"Independent","rootNodeId":"","nodes":[],"edges":[],"playerVariables":[],"saveVariables":[]}""");
    }

    [TearDown]
    public void Cleanup() => Directory.Delete(_root, true);

    internal static AvaloniaGameHostOptions Options(int saveSlots = 60,
        AvaloniaGamePresentationOptions? presentation = null,
        Func<GalNet.Runtime.Engine.GameEngine, IDisposable>? attachRun = null, Action? preparing = null) => new()
        {
            SelectProjectOptions = _ => { preparing?.Invoke(); return new() { SaveSlotCount = saveSlots }; },
            Presentation = presentation ?? new(),
            AttachRun = attachRun,
            CreateContentCatalogs = () =>
            {
                preparing?.Invoke();
                var resources = BuiltinResourceTypes.CreateCatalog();
                return (resources, BuiltinGalleryTypes.CreateCatalog(resources));
            },
            ConfigureExecution = (_, _, _, _) => { }
        };

    internal static void Configure(IServiceCollection services, string label)
    {
        var theme = new TemplateAppearance(GamePalette.Mono);
        GalNet.Sample.CrossPlatform.SampleCustomization.ConfigureServices(services);
        services
            .AddSingleton<IPlayerLocalization>(_ =>
            {
                var cultures = new CultureService();
                var provider = new HostText(label);
                cultures.RegisterProvider(provider);
                cultures.SetCulture("en-US");
                return new AvaloniaPlayerLocalization(cultures, [provider]);
            })
            .AddSingleton<LibVlcRuntime>()
            .AddScoped<IPlayerStartup, AvaloniaPlayerStartup>()
            .AddScoped<IAvaloniaPlayerSettings>(provider => new AvaloniaPlayerSettingsService(
                provider.GetRequiredService<IPlayerLocalization>(), provider.GetRequiredService<GalNet.Avalonia.GameView.Presentation.GamePresentationState>()))
            .AddScoped<IPlayerSettingsService>(provider => provider.GetRequiredService<IAvaloniaPlayerSettings>())
            .AddScoped(_ =>
            {
                var view = new PlayerView();
                view.Resources.MergedDictionaries.Add(GamePalette.Mono.CreateResources());
                view.Resources["HostLabel"] = label;
                view.Styles.Add(theme.CreateStyles());
                return view;
            });
    }

    private static Task Ui(Func<Task> action) =>
        HeadlessUnitTestSession.GetOrStartForAssembly(typeof(GeneralTest.Integration.ScreenshotTestApplication).Assembly)
            .Dispatch(async () => { await action(); return true; }, TestContext.CurrentContext.CancellationToken);

    [Test]
    public Task NativePreparationYieldsUiAndCancellationJoinsBeforeDisposingItsScope() => Ui(async () =>
    {
        using var release = new ManualResetEventSlim();
        using var cancellation = new CancellationTokenSource();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var owned = new OwnedService();
        var preparedOnUi = true;
        var builtUi = false;
        var creating = AvaloniaPlayerHost.CreateAsync(Options(), services =>
        {
            Configure(services, "Background preparation");
            services.AddSingleton(_ => owned);
            services.AddSingleton<LibVlcRuntime>(provider =>
            {
                provider.GetRequiredService<OwnedService>();
                preparedOnUi = Dispatcher.UIThread.CheckAccess();
                started.TrySetResult();
                if (!release.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException("Preparation was never released.");
                return new LibVlcRuntime(() => throw new PlatformNotSupportedException("No native video required by this test."));
            });
            services.AddScoped<IPlayerApplication>(_ => { builtUi = true; return new ApplicationProbe(); });
        }, cancellation.Token);
        try
        {
            await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            Assert.That(preparedOnUi, Is.False);
            cancellation.Cancel();
            Assert.That(creating.IsCompleted, Is.False, "The native factory must finish before its scope can be released.");
            Assert.That(owned.Disposals, Is.Zero);
        }
        finally { release.Set(); }
        try { await using var unexpected = await creating; Assert.Fail("Cancelled composition must not publish a host."); }
        catch (OperationCanceledException) { }
        Assert.That(owned.Disposals, Is.EqualTo(1));
        Assert.That(builtUi, Is.False);
    });

    [Test]
    public Task ResourcePreparationRunsOffUiAndPublishesSessionStateOnUi() => Ui(async () =>
    {
        var checks = 0;
        var notified = false;
        var options = Options(preparing: () =>
        {
            Assert.That(Dispatcher.UIThread.CheckAccess(), Is.False);
            Interlocked.Increment(ref checks);
        });
        await using var host = await AvaloniaPlayerHost.CreateAsync(options, services =>
        {
            Configure(services, "Prepared content");
            services.AddSingleton(_ => new LibVlcRuntime(() => throw new PlatformNotSupportedException("No native video required by this test.")));
            services.AddScoped<IPlayerApplication>(_ => new ApplicationProbe());
        });
        host.Session.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName != nameof(AvaloniaGameSession.IsReady)) return;
            Assert.That(Dispatcher.UIThread.CheckAccess(), Is.True);
            notified = true;
        };
        Assert.That(await host.InitializeAsync(Path.Combine(_root, "content"), Path.Combine(_root, "background-profile")), Is.True);
        Assert.That(checks, Is.EqualTo(2));
        Assert.That(notified, Is.True);
    });

    [Test]
    public Task HostCanUseApplicationUiWithoutResolvingDefaultPagesOrPlayerView() => Ui(async () =>
    {
        var application = new ApplicationProbe();
        await using (var host = await AvaloniaPlayerHost.CreateAsync(Options(), services =>
        {
            Configure(services, "Custom UI");
            services.AddScoped<IPlayerApplication>(_ => application);
            services.AddScoped<TitlePageViewModel>(_ => throw new AssertionException("The host must not resolve a title page."));
            services.AddScoped<GameShell>(_ => throw new AssertionException("The host must not choose an application shell."));
            services.AddScoped<PlayerView>(_ => throw new AssertionException("The host must not choose a player view."));
        }))
        {
            Assert.That(host.View, Is.SameAs(application.View));
            Assert.That(application.Titles, Is.EqualTo(1));
            Assert.That(await host.InitializeAsync(Path.Combine(_root, "content"), Path.Combine(_root, "custom-profile")), Is.True);
            Assert.That(application.Completed, Is.True);
            await host.SuspendAsync();
            Assert.That(application.Titles, Is.EqualTo(2));
            Assert.That(await host.HandleBackAsync(), Is.True);
            Assert.That(await host.ConfirmExitAsync(), Is.True);
        }
        Assert.That(application.Detached, Is.True);
    });

    private sealed class ApplicationProbe : IPlayerApplication
    {
        public Control View { get; } = new Border();
        public int Titles { get; private set; }
        public bool Completed { get; private set; }
        public bool Detached { get; private set; }
        public void Attach() { }
        public void Detach() => Detached = true;
        public void ShowTitle() => Titles++;
        public Task StartNewGameAsync() => Task.CompletedTask;
        public Task<bool> HandleBackAsync() => Task.FromResult(true);
        public Task<bool> ConfirmExitAsync() => Task.FromResult(true);
        public Task<string?> SelectLanguageAsync(string preferred, CancellationToken cancellationToken) => Task.FromResult<string?>(preferred);
        public void CompleteStartup(string? errorMessage) { Assert.That(errorMessage, Is.Null); Completed = true; }
    }

    [Test]
    public void ProjectResourceFallbackDoesNotHideExternalDefaultCultureOverrides()
    {
        using var localization = AvaloniaPlayerLocalization.FromEmbeddedResources([typeof(AvaloniaPlayerHostTests).Assembly]);
        Assert.That(localization["App.Title"], Is.EqualTo("Independent host"));
        Assert.That(localization["Settings.Title"], Is.EqualTo("Settings"));
        localization.AttachGame(new GalNet.GameHost.Content.GameContent
        {
            Graph = new(),
            Localization = new()
            {
                ExternalSources = [new("en-US", "override", """{"Host.OnlyEnglish":"External English"}""")]
            }
        });
        localization.ApplyCulture("zh-CN");
        Assert.That(localization["Settings.Title"], Is.EqualTo("设置"));
        Assert.That(localization["Host.OnlyEnglish"], Is.EqualTo("External English"),
            "Default-culture fallback must apply after every source has checked the selected culture.");
    }

    [Test]
    public void CommonUiResourcesContainNoSampleIdentityOrDebugText()
    {
        using var localization = AvaloniaPlayerLocalization.FromEmbeddedResources([]);
        Assert.That(localization["Onboarding.Title"], Is.EqualTo("Choose your language"));
        Assert.That(localization["Settings.Title"], Is.EqualTo("Settings"));
        Assert.That(localization["App.Title"], Is.EqualTo("#App.Title#"));
        Assert.That(localization["Debug.Menu"], Is.EqualTo("#Debug.Menu#"));
        localization.AttachGame(new GalNet.GameHost.Content.GameContent { Graph = new() });
        localization.ApplyCulture("zh-CN");
        Assert.That(localization["Settings.Title"], Is.EqualTo("设置"));
        Assert.That(localization["App.Title"], Is.EqualTo("#App.Title#"));
    }

    [Test]
    public Task IndependentHostCanInitializeAndReopenWithItsOwnConfiguration() => Ui(async () =>
    {
        var previous = PlayerTextExtension.Source;
        var profile = Path.Combine(_root, "profile");
        foreach (var label in new[] { "First", "Second" })
        {
            var host = await AvaloniaPlayerHost.CreateAsync(Options(), services => Configure(services, label));
            var window = new Window { Content = host.View, Width = 800, Height = 500 };
            window.Show();
            try
            {
                Assert.That(host.View.Resources["HostLabel"], Is.EqualTo(label));
                Assert.That(host.Services.GetRequiredService<IPlayerLocalization>().CultureService["Onboarding.Title"], Is.EqualTo(label));
                var startup = host.InitializeAsync(Path.Combine(_root, "content"), profile);
                var language = host.Services.GetRequiredService<LanguageSelectionViewModel>();
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                while (!startup.IsCompleted)
                {
                    if (language.ConfirmCommand.CanExecute(null)) language.ConfirmCommand.Execute(null);
                    await Task.Delay(10, deadline.Token);
                }
                Assert.That(await startup, Is.True);
                host.Services.GetRequiredService<TitlePageViewModel>().CanExit = false;
                Assert.That(await host.HandleBackAsync(), Is.True);
                await host.SuspendAsync();
                await host.SuspendAsync();
                Assert.That(host.Services.GetRequiredService<IGameNavigationService>().CurrentViewModel, Is.TypeOf<TitlePageViewModel>());
            }
            finally
            {
                window.Close();
                await host.DisposeAsync();
            }
            Assert.That(PlayerTextExtension.Source, Is.SameAs(previous));
        }
    });

    [Test]
    public Task ReleasingTheHostRestoresAnExistingLocalizationResolver() => Ui(async () =>
    {
        var original = PlayerTextExtension.Source;
        var existing = PlayerTextSource.Create<string>(key => "Existing:" + key, text => text, text => text);
        PlayerTextExtension.Source = existing;
        try
        {
            await using (var host = await AvaloniaPlayerHost.CreateAsync(Options(), services => Configure(services, "Owned")))
                Assert.That(PlayerTextExtension.Source, Is.Not.SameAs(existing));
            Assert.That(PlayerTextExtension.Source, Is.SameAs(existing));
        }
        finally { PlayerTextExtension.Source = original; }
    });

    [Test]
    public Task InvalidContentShowsTheStartupFailureAndDisposesNormally() => Ui(async () =>
    {
        var previous = PlayerTextExtension.Source;
        var host = await AvaloniaPlayerHost.CreateAsync(Options(), services => Configure(services, "Failure"));
        try
        {
            Assert.That(await host.InitializeAsync(Path.Combine(_root, "missing"), Path.Combine(_root, "profile")), Is.False);
            var status = host.View.FindControl<TextBlock>("StartupStatus")!;
            Assert.That(status.IsVisible, Is.True);
            Assert.That(status.Text, Is.EqualTo(host.Session.StatusMessage));
            Assert.That(host.View.FindControl<GalNet.Game.Controls.GameCanvasHost>("GameCanvas")!.IsVisible, Is.False);
        }
        finally { await host.DisposeAsync(); }
        Assert.That(PlayerTextExtension.Source, Is.SameAs(previous));
    });

    [Test]
    public Task DisposalCancelsLanguageSelectionAndPreservesThePreviousResolver() => Ui(async () =>
    {
        var previous = PlayerTextExtension.Source;
        var host = await AvaloniaPlayerHost.CreateAsync(Options(), services => Configure(services, "Cancel"));
        try
        {
            var startup = host.InitializeAsync(Path.Combine(_root, "content"), Path.Combine(_root, "cancel-profile"));
            var language = host.Services.GetRequiredService<LanguageSelectionViewModel>();
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            while (!language.ConfirmCommand.CanExecute(null) && !startup.IsCompleted)
                await Task.Delay(10, deadline.Token);
            Assert.That(language.ConfirmCommand.CanExecute(null), Is.True);
            var disposal = host.DisposeAsync().AsTask();
            await disposal.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.CatchAsync<OperationCanceledException>(async () => await startup);
            Assert.That(host.DisposeAsync().AsTask(), Is.SameAs(disposal));
            Assert.That(PlayerTextExtension.Source, Is.SameAs(previous));
            Assert.Throws<ObjectDisposedException>(() => host.InitializeAsync(null, null));
        }
        finally { await host.DisposeAsync(); }
    });

    [Test]
    public Task FailedCompositionReleasesAsyncServices() => Ui(async () =>
    {
        var previous = PlayerTextExtension.Source;
        var owned = new OwnedService();
        InvalidOperationException? failure = null;
        try
        {
            await AvaloniaPlayerHost.CreateAsync(Options(), services =>
        {
            Configure(services, "Fail");
            services.AddSingleton(_ => owned);
            services.AddScoped<IGameNavigationService>(provider =>
            {
                provider.GetRequiredService<OwnedService>();
                throw new InvalidOperationException("Composition failed.");
            });
        });
        }
        catch (InvalidOperationException error) { failure = error; }
        Assert.That(failure, Is.Not.Null);
        Assert.That(owned.Disposals, Is.EqualTo(1));
        Assert.That(PlayerTextExtension.Source, Is.SameAs(previous));
    });

    [TestCase("../escape.png", typeof(InvalidDataException))]
    [TestCase("nested/file.png", typeof(ArgumentException))]
    [TestCase("alternate:stream.png", typeof(ArgumentException))]
    [TestCase("image.jpg", typeof(ArgumentException))]
    public Task StandaloneCaptureRejectsUnsafeNamesBeforeCreatingOutput(string name, Type errorType) => Ui(() =>
    {
        var error = Assert.CatchAsync(() => SceneScreenshotWriter.SaveAsync(new GamePage(), _root, name));
        Assert.That(error, Is.TypeOf(errorType));
        Assert.That(Directory.GetFiles(_root), Is.Empty);
        return Task.CompletedTask;
    });

    private sealed class OwnedService : IAsyncDisposable
    {
        public int Disposals { get; private set; }
        public async ValueTask DisposeAsync() { await Task.Yield(); Disposals++; }
    }

    private sealed class HostText(string label) : ILocalizationProvider
    {
        public string Name => "Host";
        public IEnumerable<CultureInfo> GetAvailableCultures() => [CultureInfo.GetCultureInfo("en-US")];
        public string GetString(string key, CultureInfo culture) => label;
        public bool TryGetString(string key, CultureInfo culture, out string? value) { value = label; return true; }
        public Task ReloadAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
