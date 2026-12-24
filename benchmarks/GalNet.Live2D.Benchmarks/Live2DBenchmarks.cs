using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Threading;
using BenchmarkDotNet.Attributes;
using GalNet.Assets;
using GalNet.Avalonia.GameView.Presentation;
using GalNet.Avalonia.GameView.Services;
using GalNet.Contracts.Builtins.Assets;
using GalNet.Contracts.Builtins.Scene;
using GalNet.Live2D.CSharp;
using GalNet.Presentation.Abstractions.View;
using GalNet.Storage.FileSystem;
using SkiaSharp;

namespace GalNet.Live2D.Benchmarks;

internal static class Live2DFixture
{
    internal const string ModelId = "a1000000000000000000000000000d01";
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);
    internal static string Root { get; } = FindRoot();
    internal static string Core => Path.Combine(Root, "output/live2d-sdk/Live2DCubismCore.dll");
    internal static string Model => Path.Combine(Root, "GameTestCase/Assets/Live2D/Haru/Haru.model3.json");
    internal static string Content => Path.GetFullPath(Environment.GetEnvironmentVariable("GALNET_LIVE2D_CONTENT")
        ?? Path.Combine(Root, "output/live2d-benchmark-content"));

    internal static void Initialize()
    {
        if (!OperatingSystem.IsWindows() || RuntimeInformation.ProcessArchitecture != Architecture.X64)
            throw new PlatformNotSupportedException("The Live2D baseline requires Windows x64.");
        if (!File.Exists(Core) || !File.Exists(Model) || !File.Exists(Path.Combine(Content, "game.pak")))
            throw new FileNotFoundException("Prepare Haru, Core and the installed GameTestCase content as described in the benchmark instructions.");
        if (Application.Current is null)
            AppBuilder.Configure<Application>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false }).SetupWithoutStarting();
    }

    internal static void Wait(Func<bool> ready)
    {
        var clock = Stopwatch.StartNew();
        while (!ready())
        {
            if (clock.Elapsed > Timeout) throw new TimeoutException("Live2D benchmark timed out.");
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(1);
        }
        Dispatcher.UIThread.RunJobs();
    }

    internal static void Wait(Task task)
    {
        Wait(() => task.IsCompleted);
        task.GetAwaiter().GetResult();
    }

    internal static bool Visible(SKBitmap bitmap)
    {
        for (var y = 0; y < bitmap.Height; y += 8)
            for (var x = 0; x < bitmap.Width; x += 8)
                if (bitmap.GetPixel(x, y).Alpha != 0) return true;
        return false;
    }

    private static string FindRoot()
    {
        for (var path = new DirectoryInfo(AppContext.BaseDirectory); path is not null; path = path.Parent)
            if (File.Exists(Path.Combine(path.FullName, "GalNet.slnx"))) return path.FullName;
        throw new DirectoryNotFoundException("Repository root was not found.");
    }
}

/// <summary>Shows a new Haru instance through the installed PAK and production presenter.</summary>
public class Live2DShowBenchmark : IDisposable
{
    private AssetManager _assets = null!;
    private CSharpLive2DBackend _backend = null!;
    private GamePresentationState _state = null!;
    private AvaloniaLive2DPresenter? _presenter;

    [GlobalSetup]
    public void Setup()
    {
        Live2DFixture.Initialize();
        var types = BuiltinResourceTypes.CreateCatalog();
        var game = GameInstallation.OpenAsync(Live2DFixture.Content).GetAwaiter().GetResult();
        if (!game.IsPackaged) throw new InvalidDataException("The benchmark requires installed packed content.");
        _assets = new AssetManager(game.CreateAssetProviders(types));
        _state = new GamePresentationState();
        _backend = new CSharpLive2DBackend(Live2DFixture.Core);
    }

    [IterationSetup]
    public void PrepareShow() => _presenter = new AvaloniaLive2DPresenter(_assets, _state, _backend);

    [Benchmark]
    public void ShowFirstVisibleFrame()
    {
        var request = new LayerRenderRequest("haru", Live2DFixture.ModelId, new LayerTransform(), 0, LayerDisplayMode.Native, 1);
        var show = _presenter!.ShowAsync(request, null);
        Live2DFixture.Wait(show);
        Live2DFixture.Wait(() =>
        {
            var source = _state.Layers.Single().FrameSource;
            if (source is null) return false;
            using var frame = source.AcquireFrame();
            return frame.Texture?.SkBitmap is { } bitmap && Live2DFixture.Visible(bitmap);
        });
    }

    [IterationCleanup]
    public void CleanupShow()
    {
        if (_presenter is null) return;
        _state.HideLayer("haru");
        Live2DFixture.Wait(_presenter.DisposeAsync().AsTask());
        _presenter = null;
    }

    [GlobalCleanup]
    public void Dispose()
    {
        CleanupShow();
        if (_backend is not null) Live2DFixture.Wait(_backend.DisposeAsync().AsTask());
        _assets?.Dispose();
        GC.SuppressFinalize(this);
    }
}

/// <summary>Measures backend frame delivery with one already-loaded model.</summary>
public class Live2DFrameBenchmark : IDisposable
{
    private CSharpLive2DBackend _backend = null!;
    private ILive2DModel _model = null!;
    private int _frames;
    private int _visible;

    [GlobalSetup]
    public void Setup()
    {
        Live2DFixture.Initialize();
        _backend = new CSharpLive2DBackend(Live2DFixture.Core);
        var loading = _backend.LoadAsync(Live2DFixture.Model, frame =>
        {
            if (Volatile.Read(ref _visible) == 0)
                for (var i = 3; i < frame.Pixels.Length; i += 64)
                    if (frame.Pixels[i] != 0) { Volatile.Write(ref _visible, 1); break; }
            Interlocked.Increment(ref _frames);
        });
        Live2DFixture.Wait(loading);
        _model = loading.GetAwaiter().GetResult();
        Live2DFixture.Wait(() => Volatile.Read(ref _visible) != 0);
    }

    [Benchmark(OperationsPerInvoke = 30)]
    public void DeliverThirtyFrames()
    {
        var target = Volatile.Read(ref _frames) + 30;
        Live2DFixture.Wait(() => Volatile.Read(ref _frames) >= target);
    }

    [GlobalCleanup]
    public void Dispose()
    {
        if (_model is not null) Live2DFixture.Wait(_model.DisposeAsync().AsTask());
        if (_backend is not null) Live2DFixture.Wait(_backend.DisposeAsync().AsTask());
        GC.SuppressFinalize(this);
    }
}
