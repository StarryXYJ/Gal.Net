using System.Text.Json;
using GalNet.Contracts.Builtins;
using GalNet.Contracts.Builtins.Scene;
using GalNet.Core.Entry;
using GalNet.Core.Primitives;
using GalNet.Presentation.Abstractions.Execution;
using GalNet.Presentation.Abstractions.View;
using GalNet.Primitives.Builtins;
using GalNet.Runtime.Runtime;

namespace GeneralTest.Runtime;

public sealed class Live2DRuntimeTests
{
    [Test]
    public void ExistingRegistrationAndLayerConstructorSignaturesRemainAvailable()
    {
        Assert.That(typeof(BuiltinRegistration).GetMethods().Count(method => method.Name == "AddBuiltins" && method.GetParameters().Length == 15), Is.EqualTo(1));
        Assert.That(typeof(BuiltinRegistration).GetMethods().Count(method => method.Name == "AddBuiltinImplementations" && method.GetParameters().Length == 16), Is.EqualTo(1));
        Assert.That(typeof(BuiltinLayerModule).GetConstructor([typeof(ILayerPresenter), typeof(GalNet.Contracts.Builtins.Variants.ImageVariantsCatalog)]), Is.Not.Null);
    }

    private static async Task Execute(CompositeGameView view, GameRuntime runtime, string type, object options, PrimitiveInvocationMode mode = PrimitiveInvocationMode.Normal)
    {
        var instance = view.Dispatch(new PrimitiveEntry(type, JsonSerializer.SerializeToElement(options)), runtime, default, mode);
        await instance.PresentationCompletion;
    }

    [TestCase(PrimitiveInvocationMode.Normal)]
    [TestCase(PrimitiveInvocationMode.CatchUp)]
    public async Task Model_expression_and_layer_state_survive_restore(PrimitiveInvocationMode mode)
    {
        var presenter = new Presenter();
        using var view = new GameRegistration().AddBuiltinsWithLive2D(layerPresenter: presenter, live2DPresenter: presenter).BuildView();
        var runtime = new GameRuntime(null, "root", stateCatalog: view.StateCatalog);
        await Execute(view, runtime, BuiltinEntryIds.ShowLive2D, new { handleId = "hero", assetId = "model", transform = new { x = 42 }, opacity = .5 }, mode);
        await Execute(view, runtime, BuiltinEntryIds.Live2DExpression, new { handleId = "hero", expression = "smile" }, mode);
        await Execute(view, runtime, BuiltinEntryIds.Live2DMotion, new { handleId = "hero", group = "Tap", index = 2 }, mode);
        var layer = runtime.State.Table<Layer>().Get("hero");
        Assert.That(layer.TrySetAnimationValue("opacity", .3f, out _), Is.True);
        Assert.That(presenter.Motions, Is.EqualTo(mode == PrimitiveInvocationMode.Normal ? 1 : 0));
        var saved = runtime.CreateSnapshot();
        runtime.RestoreFrom(saved);
        await using var restorer = new StateRestoreSession(view);
        await restorer.RestoreAsync(runtime);
        Assert.That(presenter.Expressions.Last(), Is.EqualTo("smile"));
        Assert.That(presenter.Shown.Last().Transform.X, Is.EqualTo(42));
        Assert.That(presenter.Shown.Last().Opacity, Is.EqualTo(.3f));
        await Execute(view, runtime, BuiltinEntryIds.HideLayer, new { handleId = "hero" });
        Assert.That(runtime.State.Table<Layer>().Values, Is.Empty);
        Assert.That(presenter.Hidden, Does.Contain("hero"));
    }

    [Test]
    public async Task Failed_load_removes_its_layer()
    {
        var presenter = new Presenter { Fail = true };
        using var view = new GameRegistration().AddBuiltinsWithLive2D(layerPresenter: presenter, live2DPresenter: presenter).BuildView();
        var runtime = new GameRuntime(null, stateCatalog: view.StateCatalog);
        Assert.ThrowsAsync<InvalidOperationException>(() => Execute(view, runtime, BuiltinEntryIds.ShowLive2D, new { handleId = "hero", assetId = "model" }));
        Assert.That(runtime.State.Table<Layer>().Values, Is.Empty);
    }

    [Test]
    public async Task SuspendingRestoredModelDoesNotHideItsReplacement()
    {
        var presenter = new Presenter();
        using var view = new GameRegistration().AddBuiltinsWithLive2D(layerPresenter: presenter, live2DPresenter: presenter).BuildView();
        var runtime = new GameRuntime(null, stateCatalog: view.StateCatalog);
        await Execute(view, runtime, BuiltinEntryIds.ShowLive2D, new { handleId = "hero", assetId = "model" });
        runtime.RestoreFrom(runtime.CreateSnapshot());
        await using var restorer = new StateRestoreSession(view);
        await restorer.RestoreAsync(runtime);
        await Execute(view, runtime, BuiltinEntryIds.ShowLayer, new { handleId = "hero", assetId = "sprite" });
        presenter.Hidden.Clear();
        await restorer.SuspendAsync();
        Assert.That(presenter.Hidden, Is.Empty);
        Assert.That(runtime.State.Table<Layer>().Get("hero").AssetId, Is.EqualTo("sprite"));
    }

    [Test]
    public async Task SaveWithLive2DCanRestoreWithoutRegisteredBackend()
    {
        var presenter = new Presenter();
        using var source = new GameRegistration().AddBuiltinsWithLive2D(layerPresenter: presenter, live2DPresenter: presenter).BuildView();
        var original = new GameRuntime(null, "root", stateCatalog: source.StateCatalog);
        await Execute(source, original, BuiltinEntryIds.ShowLive2D, new { handleId = "hero", assetId = "model" });
        var snapshot = original.CreateSnapshot();
        using var target = new GameRegistration().AddBuiltins(layerPresenter: presenter).BuildView();
        Assert.That(target.CanExecute(BuiltinEntryIds.ShowLive2D), Is.False);
        var runtime = new GameRuntime(null, "root", stateCatalog: target.StateCatalog);
        runtime.RestoreFrom(snapshot);
        await using var restorer = new StateRestoreSession(target);
        await restorer.RestoreAsync(runtime);
        Assert.That(runtime.State.Table<Layer>().Get("hero").Live2D, Is.Not.Null);
        Assert.That(presenter.Shown, Has.Count.EqualTo(1));
    }

    private sealed class Presenter : ILayerPresenter, ILive2DPresenter
    {
        public bool Fail { get; init; }
        public List<LayerRenderRequest> Shown { get; } = [];
        public List<string?> Expressions { get; } = [];
        public List<string> Hidden { get; } = [];
        public int Motions { get; private set; }
        public Task ShowAsync(LayerRenderRequest layer, string? expression, CancellationToken cancellationToken = default)
        { if (Fail) throw new InvalidOperationException("load failed"); Shown.Add(layer); Expressions.Add(expression); return Task.CompletedTask; }
        public Task SetExpressionAsync(string handleId, string expression, CancellationToken cancellationToken = default) { Expressions.Add(expression); return Task.CompletedTask; }
        public Task PlayMotionAsync(string handleId, string group, int index, CancellationToken cancellationToken = default) { Motions++; return Task.CompletedTask; }
        public void ShowLayer(LayerRenderRequest request) { }
        public void ReplaceLayer(string handleId, string assetId) { }
        public void HideLayer(string handleId) => Hidden.Add(handleId);
        public void MoveLayer(string handleId, LayerTransform transform, float z, float durationSeconds) { }
    }
}
