using GalNet.Contracts.Builtins;
using GalNet.Contracts.Builtins.Scene;
using GalNet.Core.Primitives;
using GalNet.Presentation.Abstractions.Execution;
using GalNet.Presentation.Abstractions.View;

namespace GalNet.Primitives.Builtins;

public sealed class BuiltinLive2DModule(ILayerPresenter? presenter = null, ILive2DPresenter? live2D = null) : PrimitiveModule(
    registry =>
    {
        registry.Async<Live2DShowOptions>(BuiltinEntryIds.ShowLive2D,
            (context, options, token) => ShowLive2D(context, options, presenter, live2D, token), blocking: true,
            catchUp: (context, options, token) => ShowLive2D(context, options, null, null, token));
        registry.Immediate<LayerHandleOptions>(BuiltinEntryIds.HideLive2D, (context, options) =>
        {
            var id = options.HandleId ?? "";
            if (context.Runtime.Scene().TryGet<Layer>(id, out var layer) && layer.Live2D is not null)
                BuiltinRuntimeActions.HideLayer(context.Runtime, presenter, id);
        }, (context, options) =>
        {
            var id = options.HandleId ?? "";
            if (context.Runtime.Scene().TryGet<Layer>(id, out var layer) && layer.Live2D is not null)
                BuiltinRuntimeActions.HideLayer(context.Runtime, null, id);
        });
        registry.Async<Live2DExpressionOptions>(BuiltinEntryIds.Live2DExpression, async (context, options, token) =>
        {
            var layer = RequireLive2D(context, options.HandleId);
            if (live2D is not null) await live2D.SetExpressionAsync(options.HandleId, options.Expression, token).ConfigureAwait(false);
            context.Runtime.State.Update(() => layer.Live2D!.Expression = options.Expression);
        }, blocking: true, catchUp: (context, options, token) =>
        {
            token.ThrowIfCancellationRequested();
            var layer = RequireLive2D(context, options.HandleId);
            context.Runtime.State.Update(() => layer.Live2D!.Expression = options.Expression);
            return Task.CompletedTask;
        });
        registry.Async<Live2DMotionOptions>(BuiltinEntryIds.Live2DMotion, (context, options, token) =>
        {
            _ = RequireLive2D(context, options.HandleId);
            return live2D?.PlayMotionAsync(options.HandleId, options.Group, options.Index, token) ?? Task.CompletedTask;
        }, blocking: true, catchUp: (context, options, token) => { token.ThrowIfCancellationRequested(); _ = RequireLive2D(context, options.HandleId); return Task.CompletedTask; });
    })
{
    private static async Task ShowLive2D(PrimitiveCreateContext context, Live2DShowOptions options, ILayerPresenter? presenter, ILive2DPresenter? live2D, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(options.HandleId) || string.IsNullOrWhiteSpace(options.AssetId)) throw new InvalidDataException("Live2D requires a handle and model resource.");
        var request = new LayerRenderRequest(options.HandleId, options.AssetId, Arguments.Json<LayerTransform>(options.Transform) ?? new LayerTransform(), options.Z, options.DisplayMode ?? LayerDisplayMode.Native, options.Opacity);
        Layer layer = null!;
        context.Runtime.State.Update(() =>
        {
            BuiltinRuntimeActions.ShowLayer(context.Runtime, null, request);
            layer = context.Runtime.State.Table<Layer>().Get(options.HandleId);
            layer.Live2D = new();
        });
        presenter?.HideLayer(options.HandleId);
        try { if (live2D is not null) await live2D.ShowAsync(request, null, token).ConfigureAwait(false); }
        catch
        {
            context.Runtime.State.Update(() =>
            {
                if (context.Runtime.Scene().TryGet<Layer>(options.HandleId, out var current) && ReferenceEquals(current, layer))
                    context.Runtime.Scene().Remove<Layer>(options.HandleId, out _);
            });
            throw;
        }
    }

    private static Layer RequireLive2D(PrimitiveCreateContext context, string id) =>
        context.Runtime.Scene().TryGet<Layer>(id, out var layer) && layer.Live2D is not null ? layer :
            throw new InvalidOperationException($"Layer '{id}' is not an active Live2D instance.");

}
