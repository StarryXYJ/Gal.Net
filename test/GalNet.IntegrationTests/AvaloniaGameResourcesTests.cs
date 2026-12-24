using Avalonia.Headless;
using GalNet.Avalonia.GameHost;
using GalNet.Avalonia.GameView.Presentation;
using GalNet.Core.Assets;
using GalNet.Rendering.Scene;
using GeneralTest.Integration;

namespace GalNet.IntegrationTests;

[NonParallelizable]
public sealed class AvaloniaGameResourcesTests
{
    [Test]
    public async Task PartialPreloadFailureReleasesSuccessfulAcquisitions()
    {
        var ui = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(ScreenshotTestApplication).Assembly);
        await ui.Dispatch<bool>(async () =>
        {
            using var texture = new SceneTexture(LayerImageFallback.MissingImage);
            using var assets = new Assets(texture);
            Assert.ThrowsAsync<IOException>(() => AvaloniaGameResources.CreateAsync(assets,
                (_, _) => Task.FromResult<IReadOnlyList<IGameFile>>([new Source("ok"), new Source("fail")]),
                (_, _) => Task.FromResult(Array.Empty<GalNet.Contracts.Builtins.Scene.EffectProgramResource>())));
            Assert.That(assets.Released, Is.EqualTo(1));
            await Task.CompletedTask;
            return true;
        }, TestContext.CurrentContext.CancellationToken);
    }

    [Test]
    public async Task DefaultPresentationUsesAndReleasesInjectedAdapters()
    {
        var ui = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(ScreenshotTestApplication).Assembly);
        await ui.Dispatch<bool>(async () =>
        {
            using var texture = new SceneTexture(LayerImageFallback.MissingImage);
            using var assets = new Assets(texture);
            using var files = new GalNet.Assets.AssetFileMaterializer(assets);
            var audio = new Audio();
            var layers = new Layers(texture);
            var video = new Video();
            var live2D = new Live2D();
            var options = new AvaloniaGamePresentationOptions
            {
                CreateLayers = _ => layers,
                CreateAudioHost = (_, _) => audio,
                CreateLive2DBackend = actualAssets =>
                {
                    Assert.That(actualAssets, Is.SameAs(assets));
                    return live2D;
                },
                CreateVideoPresenter = (actualAssets, _, actualFiles) =>
                {
                    Assert.That(actualAssets, Is.SameAs(assets));
                    Assert.That(actualFiles, Is.SameAs(files));
                    return video;
                }
            };
            var presentation = await AvaloniaGamePresentation.CreateAsync(
                new GalNet.Avalonia.GameView.Presentation.GamePresentationState(),
                new GalNet.Avalonia.GameView.Page.GamePage(), assets,
                new Dictionary<string, AssetHandle<SceneTexture>>(), [], files,
                (registration, _) => registration.RegisterSchema(new GalNet.Core.Entry.DefaultEntryModule("custom")), [], options);
            Assert.That(presentation.Audio, Is.SameAs(audio));
            Assert.That(presentation.Video, Is.SameAs(video));
            Assert.That(presentation.Live2D, Is.SameAs(live2D));
            var closing = presentation.DisposeAsync().AsTask();
            await closing;
            Assert.That(presentation.DisposeAsync().AsTask(), Is.SameAs(closing));
            Assert.That(audio.Disposals, Is.EqualTo(1));
            Assert.That(layers.Disposals, Is.EqualTo(1));
            Assert.That(video.Disposals, Is.EqualTo(1));
            Assert.That(live2D.Disposals, Is.EqualTo(1));
            return true;
        }, TestContext.CurrentContext.CancellationToken);
    }

    [Test]
    public async Task Live2DIsOptionalAndFailedCompositionReleasesIt()
    {
        var ui = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(ScreenshotTestApplication).Assembly);
        await ui.Dispatch<bool>(async () =>
        {
            using var texture = new SceneTexture(LayerImageFallback.MissingImage);
            using var assets = new Assets(texture);
            using var files = new GalNet.Assets.AssetFileMaterializer(assets);
            AvaloniaGamePresentationOptions Options() => new()
            {
                CreateLayers = _ => new Layers(texture),
                CreateAudioHost = (_, _) => new Audio(),
                CreateVideoPresenter = (_, _, _) => new Video()
            };
            var presentation = await AvaloniaGamePresentation.CreateAsync(
                new GamePresentationState(), new GalNet.Avalonia.GameView.Page.GamePage(), assets,
                new Dictionary<string, AssetHandle<SceneTexture>>(), [], files,
                (registration, _) => registration.RegisterSchema(new GalNet.Core.Entry.DefaultEntryModule("custom")), [], Options());
            Assert.That(presentation.Live2D, Is.Null);
            await presentation.DisposeAsync();

            var live2D = new Live2D();
            var options = new AvaloniaGamePresentationOptions
            {
                CreateLayers = _ => new Layers(texture),
                CreateAudioHost = (_, _) => new Audio(),
                CreateVideoPresenter = (_, _, _) => new Video(),
                CreateLive2DBackend = _ => live2D
            };
            try
            {
                await AvaloniaGamePresentation.CreateAsync(
                    new GamePresentationState(), new GalNet.Avalonia.GameView.Page.GamePage(), assets,
                    new Dictionary<string, AssetHandle<SceneTexture>>(), [], files,
                    (_, _) => throw new IOException("Composition failed."), [], options);
                Assert.Fail("Composition should fail.");
            }
            catch (IOException error) { Assert.That(error.Message, Is.EqualTo("Composition failed.")); }
            Assert.That(live2D.Disposals, Is.EqualTo(1));
            return true;
        }, TestContext.CurrentContext.CancellationToken);
    }

    [Test]
    public async Task FailedVideoBackendCreationReleasesPreviouslyCreatedAudioAndLayers()
    {
        var ui = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(ScreenshotTestApplication).Assembly);
        await ui.Dispatch<bool>(async () =>
        {
            using var texture = new SceneTexture(LayerImageFallback.MissingImage);
            using var assets = new Assets(texture);
            using var files = new GalNet.Assets.AssetFileMaterializer(assets);
            var audio = new Audio();
            var layers = new Layers(texture);
            Assert.ThrowsAsync<IOException>(() => AvaloniaGamePresentation.CreateAsync(
                new GalNet.Avalonia.GameView.Presentation.GamePresentationState(),
                new GalNet.Avalonia.GameView.Page.GamePage(), assets,
                new Dictionary<string, AssetHandle<SceneTexture>>(), [], files, (_, _) => { }, [], new()
                {
                    CreateLayers = _ => layers,
                    CreateAudioHost = (_, _) => audio,
                    CreateVideoPresenter = (_, _, _) => throw new IOException("Video backend unavailable.")
                }));
            Assert.That(audio.Disposals, Is.EqualTo(1));
            Assert.That(layers.Disposals, Is.EqualTo(1));
            await Task.CompletedTask;
            return true;
        }, TestContext.CurrentContext.CancellationToken);
    }

    private sealed class Video : GalNet.Presentation.Abstractions.View.IVideoPresenter, IDisposable, IAsyncDisposable
    {
        public int Disposals { get; private set; }
        public Task PlayVideoAsync(GalNet.Presentation.Abstractions.View.VideoRenderRequest request, CancellationToken cancellationToken) => Task.CompletedTask;
        public void AdvanceVideo(string playbackId) { }
        public void StopVideo(string handleId) { }
        public void Dispose() => throw new InvalidOperationException("Prefer asynchronous video cleanup.");
        public async ValueTask DisposeAsync() { await Task.Yield(); Disposals++; }
    }

    private sealed class Live2D : GalNet.Presentation.Abstractions.View.ILive2DBackend
    {
        public int Disposals { get; private set; }
        public event Action<Exception>? Failed { add { } remove { } }
        public Task<GalNet.Presentation.Abstractions.View.ILive2DModel> LoadAsync(string modelFile,
            Action<GalNet.Presentation.Abstractions.View.Live2DFrame> onFrame, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
        public ValueTask DisposeAsync() { Disposals++; return ValueTask.CompletedTask; }
    }

    private sealed class Layers(SceneTexture texture) : IGamePageLayerFactory, IDisposable
    {
        public int Disposals { get; private set; }
        public SceneTexture ResolveTexture(string assetId) => texture;
        public void Dispose() => Disposals++;
    }
    private sealed class Audio : GalNet.Contracts.Builtins.Audio.IAudioPlaybackHost
    {
        public int Disposals { get; private set; }
        public GalNet.Contracts.Builtins.Audio.AudioBackendCapabilities Capabilities => GalNet.Contracts.Builtins.Audio.AudioBackendCapabilities.None;
        public GalNet.Contracts.Builtins.Audio.ISEffectCatalog SEffects => GalNet.Contracts.Builtins.Audio.SEffectCatalog.Empty;
        public event Action<GalNet.Contracts.Builtins.Audio.AudioBackendEvent>? EventReceived { add { } remove { } }
        public Task ApplyAsync(GalNet.Contracts.Builtins.Audio.AudioBackendRequest request, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public void Dispose() => Disposals++;
    }

    private sealed class Assets(SceneTexture texture) : IAssetManager
    {
        public int Released { get; private set; }
        public Task<AssetHandle<T>?> AcquireAsync<T>(string id, CancellationToken ct = default) where T : class =>
            id == "fail" ? Task.FromException<AssetHandle<T>?>(new IOException("decode failed")) :
            Task.FromResult<AssetHandle<T>?>(new(id, "sprite", (T)(object)texture, () => Released++));
        public Task<AssetHandle<T>?> AcquireByPathAsync<T>(string path, CancellationToken ct = default) where T : class => throw new NotSupportedException();
        public Task<IGameFile?> GetFileAsync(string assetId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<IGameFile>> GetFilesAsync(string? typeId = null, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<IGameFile>>([]);
        public void RegisterDecoder<T>(string resourceTypeId, IAssetDecoder<T> decoder) where T : class { }
        public void RegisterProvider(IAssetProvider provider) { }
        public void Dispose() { }
    }
    private sealed record Source(string Id) : IGameFile
    {
        public string Path => Id;
        public string TypeId => "sprite";
        public AssetMeta Metadata => null!;
        public long Length => 0;
        public string? Hash => null;
        public Stream OpenRead() => throw new NotSupportedException();
        public byte[] ReadAllBytes() => throw new NotSupportedException();
        public Task<byte[]> ReadAllBytesAsync(CancellationToken ct = default) => throw new NotSupportedException();
    }
}
