using GalNet.Contracts.Builtins;
using GalNet.Contracts.Builtins.Scene;
using GalNet.Contracts.Builtins.Variants;
using GalNet.Core.Primitives;
using GalNet.Presentation.Abstractions.Execution;
using GalNet.Presentation.Abstractions.View;

namespace GalNet.Primitives.Builtins;

public sealed class BuiltinLayerModule(ILayerPresenter? presenter, ImageVariantsCatalog? imageVariants, ILive2DPresenter? live2D) : PrimitiveModule(
    registry =>
    {
        var variants = imageVariants ?? ImageVariantsCatalog.Empty;
        registry.ValidateState((_, state) =>
        {
            foreach (var layer in state.Table<Layer>().Values) LayerVariantsRuntime.ValidateContent(layer, variants);
        });
        registry.State<Layer>(BuiltinJson.StateTypeInfo<Layer>(), "builtin.layers", value => value.Id, async context =>
        {
            foreach (var layer in context.Runtime.State.Table<Layer>().Values) LayerVariantsRuntime.ValidateContent(layer, variants);
            foreach (var layer in context.Runtime.State.Table<Layer>().Values.Where(value => !value.IsVideo && value.Visible))
            {
                if (layer.Live2D is not null)
                {
                    if (live2D is null)
                    {
                        GalNet.Runtime.Logging.GameLog.Logger.Warning("Skipping restored Live2D layer {LayerId}: no Live2D presenter is registered", layer.Id);
                        continue;
                    }
                    context.Own(() =>
                    {
                        if (context.Runtime.State.Table<Layer>().TryGet(layer.Id, out var current) && ReferenceEquals(current, layer))
                            presenter?.HideLayer(layer.Id);
                        return Task.CompletedTask;
                    });
                    await live2D.ShowAsync(Request(layer), layer.Live2D.Expression, context.CancellationToken).ConfigureAwait(false);
                }
                else if (presenter is not null)
                {
                    context.Own(() => { presenter.HideLayer(layer.Id); return Task.CompletedTask; });
                    presenter.ShowLayer(Request(layer));
                }
            }
        }, validate: LayerVariantsRuntime.ValidateShape, version: 2, keySpace: BuiltinScene.KeySpace);
        registry.Register<VariantsShowOptions>(BuiltinEntryIds.ShowVariants, (context, options) => Immediate(context, presenter,
            target => LayerVariantsRuntime.Show(context, options, variants, target)));
        registry.Register<VariantsSelectOptions>(BuiltinEntryIds.SelectVariants, (context, options) => Immediate(context, presenter,
            target => LayerVariantsRuntime.Select(context, options, variants, target)));
        registry.Register<LayerShowOptions>(BuiltinEntryIds.ShowLayer, (context, options) => Immediate(context, presenter, target =>
            BuiltinRuntimeActions.ShowLayer(context.Runtime, target, new LayerRenderRequest(
                options.HandleId ?? "", options.AssetId ?? "", Arguments.Json<LayerTransform>(options.Transform) ?? new LayerTransform(),
                options.Z, options.DisplayMode ?? LayerDisplayMode.Native, options.Opacity,
                Flipbook: Arguments.Json<FlipbookDefinition>(options.Flipbook)?.Clone()))));
        registry.Register<LayerColorOptions>(BuiltinEntryIds.ShowColorLayer, (context, options) => Immediate(context, presenter, target =>
            BuiltinRuntimeActions.ShowLayer(context.Runtime, target, new LayerRenderRequest(
                options.HandleId ?? "", "", Arguments.Json<LayerTransform>(options.Transform) ?? new LayerTransform(),
                options.Z, LayerDisplayMode.Native, options.Opacity, options.Color ?? "") { Overlay = options.Overlay })));
        registry.Register<LayerHandleOptions>(BuiltinEntryIds.HideLayer, (context, options) => Immediate(context, presenter, target =>
            BuiltinRuntimeActions.HideLayer(context.Runtime, target, options.HandleId ?? "")));
        registry.Register<LayerMoveOptions>(BuiltinEntryIds.MoveLayer, (context, options) => Immediate(context, presenter, target =>
            BuiltinRuntimeActions.MoveLayer(
                context.Runtime,
                target,
                options.HandleId ?? "",
                Arguments.Json<LayerTransform>(options.Transform) ?? new LayerTransform(),
                options.Z,
                options.Duration)));
        registry.Register<LayerReplaceOptions>(BuiltinEntryIds.ReplaceLayer, (context, options) => Immediate(context, presenter, target =>
            BuiltinRuntimeActions.ReplaceLayer(
                context.Runtime,
                target,
                options.HandleId ?? "",
                options.AssetId ?? "")));
    })
{
    public BuiltinLayerModule(ILayerPresenter? presenter = null, ImageVariantsCatalog? imageVariants = null) : this(presenter, imageVariants, null) { }

    internal static LayerRenderRequest Request(Layer layer) => new(layer.Id, layer.AssetId, layer.Transform.Clone(), layer.Z,
        layer.DisplayMode, layer.Opacity, layer.Color, layer.Flipbook?.Clone()) { Overlay = layer.Overlay };

    private static ImmediatePrimitiveInstance Immediate(PrimitiveCreateContext context, ILayerPresenter? presenter,
        Action<ILayerPresenter?> action) => new(() => action(presenter), batchId: context.BatchId, catchUp: () => action(null));
}
