using GalNet.Avalonia.GameView.Presentation;
using GalNet.Avalonia.GameView.Services;
using GalNet.Contracts.Builtins.Scene;
using GalNet.Core.Assets;
using GalNet.Presentation.Abstractions.View;

namespace GeneralTest.Presentation;

public sealed class Live2DPresenterTests
{
    [Test]
    public async Task Layer_hide_releases_model_and_file_lease()
    {
        var state = new GamePresentationState();
        var backend = new Backend();
        var files = new Files();
        await using var presenter = new AvaloniaLive2DPresenter(null!, state, backend, new Dispatcher(), files);
        await presenter.ShowAsync(Request("hero"), "smile");
        await presenter.PlayMotionAsync("hero", "Tap", 2);
        Assert.That(backend.Model.Expression, Is.EqualTo("smile"));
        Assert.That(backend.Model.Motion, Is.EqualTo(("Tap", 2)));
        Assert.That(state.Layers.Single().X, Is.EqualTo(12));
        state.HideLayer("hero");
        await files.Released.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.That(backend.Model.Disposed, Is.True);
        Assert.That(state.Layers, Is.Empty);
    }

    [Test]
    public async Task Replacement_while_loading_cannot_remove_the_new_layer()
    {
        var state = new GamePresentationState();
        var backend = new Backend { Delay = true };
        var files = new Files();
        await using var presenter = new AvaloniaLive2DPresenter(null!, state, backend, new Dispatcher(), files);
        var loading = presenter.ShowAsync(Request("hero"), null);
        await backend.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var replacement = new GalNet.Rendering.Scene.SceneLayerItem { HandleId = "hero" };
        state.SetLayer("hero", replacement);
        Assert.ThrowsAsync<TaskCanceledException>(async () => await loading);
        await files.Released.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.That(state.Layers.Single().FrameSource, Is.Null);
    }

    [Test]
    public async Task Synchronous_file_preparation_does_not_block_the_show_caller()
    {
        var state = new GamePresentationState();
        var backend = new Backend();
        using var files = new BlockingFiles();
        await using var presenter = new AvaloniaLive2DPresenter(null!, state, backend, new Dispatcher(), files);
        var returned = new TaskCompletionSource<Task>(TaskCreationOptions.RunContinuationsAsynchronously);
        var caller = new Thread(() =>
        {
            try { returned.TrySetResult(presenter.ShowAsync(Request("hero"), null)); }
            catch (Exception error) { returned.TrySetException(error); }
        }) { IsBackground = true };
        caller.Start();
        try
        {
            await files.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            var show = await returned.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.That(show.IsCompleted, Is.False);
            files.Continue.Set();
            await show.WaitAsync(TimeSpan.FromSeconds(5));
            state.HideLayer("hero");
        }
        finally { files.Continue.Set(); }
    }

    [Test]
    public async Task Hiding_layer_cancels_background_file_preparation()
    {
        var state = new GamePresentationState();
        using var files = new BlockingFiles();
        await using var presenter = new AvaloniaLive2DPresenter(null!, state, new Backend(), new Dispatcher(), files);
        var show = presenter.ShowAsync(Request("hero"), null);
        await files.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        state.HideLayer("hero");
        Assert.ThrowsAsync<TaskCanceledException>(async () => await show.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.That(state.Layers, Is.Empty);
    }

    private static LayerRenderRequest Request(string id) => new(id, "model", new LayerTransform { X = 12 }, 3, LayerDisplayMode.Native, .5f);

    private sealed class Files : IAssetFileSetMaterializer
    {
        public TaskCompletionSource Released { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<AssetFileSetLease> AcquireAsync(string assetId, CancellationToken cancellationToken = default) =>
            Task.FromResult(new AssetFileSetLease(assetId, "model.model3.json", () => Released.TrySetResult()));
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
    private sealed class BlockingFiles : IAssetFileSetMaterializer, IDisposable
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public ManualResetEventSlim Continue { get; } = new(false);
        public Task<AssetFileSetLease> AcquireAsync(string assetId, CancellationToken cancellationToken = default)
        {
            Started.TrySetResult();
            Continue.Wait(cancellationToken);
            return Task.FromResult(new AssetFileSetLease(assetId, "model.model3.json", () => { }));
        }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        public void Dispose() => Continue.Dispose();
    }
    private sealed class Backend : ILive2DBackend
    {
        public event Action<Exception>? Failed { add { } remove { } }
        public Model Model { get; } = new();
        public bool Delay { get; init; }
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async Task<ILive2DModel> LoadAsync(string modelFile, Action<Live2DFrame> onFrame, CancellationToken cancellationToken = default)
        {
            Started.TrySetResult();
            if (Delay) await Task.Delay(Timeout.Infinite, cancellationToken);
            onFrame(new Live2DFrame(1, 1, [255, 0, 0, 255]));
            return Model;
        }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
    private sealed class Model : ILive2DModel
    {
        public string? Expression { get; private set; }
        public (string, int) Motion { get; private set; }
        public bool Disposed { get; private set; }
        public Task SetExpressionAsync(string expression, CancellationToken cancellationToken = default) { Expression = expression; return Task.CompletedTask; }
        public Task PlayMotionAsync(string group, int index, CancellationToken cancellationToken = default) { Motion = (group, index); return Task.CompletedTask; }
        public ValueTask DisposeAsync() { Disposed = true; return ValueTask.CompletedTask; }
    }
    private sealed class Dispatcher : IAvaloniaUiDispatcher
    {
        public void Dispatch(Action action) => action();
        public void Post(Action action) => action();
        public Task InvokeAsync(Func<Task> action) => action();
        public Task<T> InvokeAsync<T>(Func<Task<T>> action) => action();
    }
}
