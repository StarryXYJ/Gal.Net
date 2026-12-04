using System.Collections.ObjectModel;
using System.ComponentModel;
using Avalonia.Headless;
using GalNet.Avalonia.GameView.Services;
using GalNet.Contracts.Builtins.Gallery;
using GalNet.Media.LibVlc;
using GalNet.Presentation.Abstractions.Application;
using LibVLCSharp.Shared;

namespace GeneralTest.Presentation;

[NonParallelizable]
public sealed class LibVlcFactoryNativeTests
{
    [Explicit("Requires GALNET_VIDEO_LIBVLC; checks actual video-gallery decoding and thumbnails.")]
    [TestCase("mp4-h264-aac.mp4")]
    [TestCase("mp4-hevc-aac.mp4")]
    [TestCase("webm-vp8-vorbis.webm")]
    [TestCase("webm-vp9-vorbis.webm")]
    [TestCase("webm-vp9-opus.webm")]
    [TestCase("webm-av1-opus.webm")]
    [TestCase("mkv-h264-aac.mkv")]
    [TestCase("mkv-h264-opus.mkv")]
    [TestCase("avi-mpeg4-mp3.avi")]
    [TestCase("avi-mpeg4-pcm.avi")]
    public Task GalleryDecodesSelectedVideoFormats(string name) =>
        HeadlessUnitTestSession.GetOrStartForAssembly(typeof(ThemeTestApplication).Assembly).Dispatch(async () =>
        {
            var native = Environment.GetEnvironmentVariable("GALNET_VIDEO_LIBVLC") ?? throw new InvalidOperationException("Set GALNET_VIDEO_LIBVLC.");
            var repository = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
            while (repository is not null && !File.Exists(Path.Combine(repository.FullName, "GalNet.slnx"))) repository = repository.Parent;
            var media = Path.Combine(repository!.FullName, "test/GalNet.Editor.Shared.Tests/Fixtures/VideoProfiles", name);
            var factory = new LibVlcFactory(new() { NativeLibraryDirectory = native, PluginDirectory = Path.Combine(native, "plugins") });
            using var gallery = new GalleryMediaService(new Session(media), factory);
            var item = new GalleryItemData(new GalleryItem { Id = 1, TypeId = "video", ResourceId = "video" }, true);
            using var thumbnail = await gallery.LoadVideoThumbnailAsync(item);
            Assert.That(thumbnail?.PixelSize.Width, Is.GreaterThan(0), gallery.LastError);
            gallery.PlayVideo(item);
            var deadline = DateTime.UtcNow.AddSeconds(8);
            while (DateTime.UtcNow < deadline && gallery.VideoPlayer?.IsPlaying != true) await Task.Delay(30);
            Assert.That(gallery.VideoPlayer?.IsPlaying, Is.True, gallery.LastError);
            while (DateTime.UtcNow < deadline)
            {
                using var frame = gallery.VideoLayer.FrameSource?.AcquireFrame();
                if (frame?.Texture?.SkBitmap?.Width > 0) break;
                await Task.Delay(30);
            }
            using (var frame = gallery.VideoLayer.FrameSource?.AcquireFrame())
                Assert.That(frame?.Texture?.SkBitmap?.Width, Is.GreaterThan(0), name);
            gallery.StopVideo();
            Assert.That(gallery.VideoLayer.FrameSource, Is.Null);
            return true;
        }, TestContext.CurrentContext.CancellationToken);

    [Test, Explicit("Requires GALNET_VIDEO_ASSETS and GALNET_VIDEO_LIBVLC; exercises real Gallery playback and thumbnails.")]
    public Task Sessions_share_native_configuration_and_keep_independent_ownership() =>
        HeadlessUnitTestSession.GetOrStartForAssembly(typeof(ThemeTestApplication).Assembly).Dispatch(async () =>
        {
            var native = Environment.GetEnvironmentVariable("GALNET_VIDEO_LIBVLC") ?? throw new InvalidOperationException("Set GALNET_VIDEO_LIBVLC.");
            var assets = Environment.GetEnvironmentVariable("GALNET_VIDEO_ASSETS") ?? throw new InvalidOperationException("Set GALNET_VIDEO_ASSETS.");
            var factory = new LibVlcFactory(new()
            {
                UseSystemLibraries = OperatingSystem.IsLinux(),
                NativeLibraryDirectory = OperatingSystem.IsLinux() ? null : native,
                PluginDirectory = Path.Combine(native, "plugins")
            });
            using var runtime = new LibVlcRuntime(factory: factory);
            Assert.That(runtime.Instance, Is.Not.Null, runtime.InitializationError);
            using (var independent = factory.Create()) Assert.That(independent.Version, Is.EqualTo(runtime.Instance!.Version));
            Assert.That(factory.NativeVersion, Does.StartWith("3."));
            Assert.That(Environment.GetEnvironmentVariable("VLC_PLUGIN_PATH"), Is.EqualTo(factory.Options.PluginDirectory));

            using var gallery = new GalleryMediaService(new Session(Path.Combine(assets, "Video", "niko.mp4")), factory);
            var item = new GalleryItemData(new GalleryItem { Id = 1, TypeId = "video", ResourceId = "video" }, true);
            using var thumbnail = await gallery.LoadVideoThumbnailAsync(item);
            Assert.That(thumbnail, Is.Not.Null, gallery.LastError);
            Assert.That(thumbnail!.PixelSize.Width, Is.GreaterThan(0));
            gallery.PlayVideo(item);
            Assert.That(gallery.LastError, Is.Null);
            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (gallery.VideoPlayer?.IsPlaying != true && DateTime.UtcNow < deadline) await Task.Delay(50);
            Assert.That(gallery.VideoPlayer!.IsPlaying, Is.True);
            while (DateTime.UtcNow < deadline)
            {
                using (var frame = gallery.VideoLayer.FrameSource!.AcquireFrame())
                    if (frame.Texture is not null) break;
                await Task.Delay(20);
            }
            using (var frame = gallery.VideoLayer.FrameSource!.AcquireFrame())
                Assert.That(frame.Texture?.SkBitmap?.Width, Is.GreaterThan(0), "Gallery must decode through shared pixel output without a native child window.");
            gallery.StopVideo();
            Assert.That(gallery.VideoLayer.FrameSource, Is.Null);
            using var media = new Media(runtime.Instance!, Path.Combine(assets, "Video", "niko.mp4"), FromType.FromPath);
            await media.Parse(MediaParseOptions.ParseLocal).WaitAsync(TimeSpan.FromSeconds(5));
            Assert.That(media.Duration, Is.GreaterThan(0), "Disposing the independent session must not dispose the runtime session.");

            var otherPlugins = Path.Combine(Path.GetTempPath(), "galnet-vlc-conflict-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(otherPlugins);
            try
            {
                var conflict = new LibVlcFactory(factory.Options with { PluginDirectory = otherPlugins });
                Assert.That(Assert.Throws<InvalidOperationException>(() => conflict.Create())!.Message, Does.Contain("already been initialized"));
                Assert.That(Environment.GetEnvironmentVariable("VLC_PLUGIN_PATH"), Is.EqualTo(factory.Options.PluginDirectory));
            }
            finally { Directory.Delete(otherPlugins); }
            TestContext.Out.WriteLine($"LibVLC {factory.NativeVersion}; native={factory.Options.NativeLibraryDirectory}; plugins={factory.Options.PluginDirectory}");
            return true;
        }, TestContext.CurrentContext.CancellationToken);

    private sealed class Session(string mediaPath) : IGameSessionService, IGameGallerySession, IGalleryResourceResolver
    {
        public string GameTitle => "Native media";
        public string StatusMessage => "";
        public bool IsReady => true;
        public bool IsPlaying => false;
        public bool CanContinue => false;
        public ReadOnlyObservableCollection<GameSaveSlot> SaveSlots { get; } = new(new ObservableCollection<GameSaveSlot>());
        public IGalleryDataSource? GalleryDataSource => null;
        public IGalleryResourceResolver GalleryResources => this;
        public string? ResolvePath(string resourceId) => mediaPath;
        public event PropertyChangedEventHandler? PropertyChanged { add { } remove { } }
        public Task StartNewGameAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task ContinueAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task StopAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task SaveAsync(int slotIndex, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task LoadAsync(int slotIndex, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
