using System.Text.Json;
using GalNet.Core.Entry;
using GalNet.Core.Parameters;
using GalNet.Core.Primitives;

namespace GalNet.Contracts.Builtins;

/// <summary>Independent built-in schema modules; no execution service is created.</summary>
public static class BuiltinSchemas
{
    public static IReadOnlyList<IEntryModule> CreateAllModules() => Array.AsReadOnly<IEntryModule>(
    [
        CreateDialogueModule(),
        CreateNvlModule(),
        CreateLayersModule(),
        CreateLive2DModule(),
        CreateAnimationsModule(),
        CreateAudioModule(),
        CreateVideoModule(),
        CreateEffectsModule(),
        CreateParticlesModule(),
        CreateFlowModule(),
        CreateVariablesModule(),
        CreateGalleryModule(),
        CreateSteamModule(),
        CreateTransitionsModule(),
        CreateVoiceModule(),
        CreateCustomActionsModule()
    ]);

    public static IEntryModule CreateDialogueModule() => new DefaultEntryModule("dialogue",
    [
        Reading<DialogueTextOptions>(BuiltinEntryIds.Text),
        DefaultPrimitiveEntryBase.ForDto<TextCardOptions>(BuiltinEntryIds.TextCard),
        new DefaultPrimitiveEntryBase(BuiltinEntryIds.ShowDialogue, DynamicParameterTable.Empty),
        new DefaultPrimitiveEntryBase(BuiltinEntryIds.HideDialogue, DynamicParameterTable.Empty)
    ]);

    public static IEntryModule CreateNvlModule() => new DefaultEntryModule("nvl",
    [
        new DefaultPrimitiveEntryBase(BuiltinEntryIds.ShowNvl, DynamicParameterTable.Empty),
        new DefaultPrimitiveEntryBase(BuiltinEntryIds.HideNvl, DynamicParameterTable.Empty),
        new DefaultPrimitiveEntryBase(BuiltinEntryIds.ClearNvl, DynamicParameterTable.Empty),
        Reading<NvlAppendOptions>(BuiltinEntryIds.AppendNvl)
    ]);

    public static IEntryModule CreateLayersModule() => new DefaultEntryModule("layers",
    [
        DefaultPrimitiveEntryBase.ForDto<LayerShowOptions>(BuiltinEntryIds.ShowLayer, BuiltinArgumentValidation.ValidateLayerObjects),
        DefaultPrimitiveEntryBase.ForDto<LayerColorOptions>(BuiltinEntryIds.ShowColorLayer, BuiltinArgumentValidation.ValidateLayerObjects),
        DefaultPrimitiveEntryBase.ForDto<LayerHandleOptions>(BuiltinEntryIds.HideLayer),
        DefaultPrimitiveEntryBase.ForDto<LayerMoveOptions>(BuiltinEntryIds.MoveLayer, BuiltinArgumentValidation.ValidateLayerObjects),
        DefaultPrimitiveEntryBase.ForDto<LayerReplaceOptions>(BuiltinEntryIds.ReplaceLayer),
        DefaultPrimitiveEntryBase.ForDto<VariantsShowOptions>(BuiltinEntryIds.ShowVariants, VariantsArgumentValidation.Show, validatePartialArguments: static _ => { }),
        DefaultPrimitiveEntryBase.ForDto<VariantsSelectOptions>(BuiltinEntryIds.SelectVariants, VariantsArgumentValidation.Select, validatePartialArguments: static _ => { })
    ]);

    public static IEntryModule CreateLive2DModule() => new DefaultEntryModule("live2d",
    [
        DefaultPrimitiveEntryBase.ForDto<Live2DShowOptions>(BuiltinEntryIds.ShowLive2D, BuiltinArgumentValidation.ValidateLayerObjects),
        DefaultPrimitiveEntryBase.ForDto<LayerHandleOptions>(BuiltinEntryIds.HideLive2D),
        DefaultPrimitiveEntryBase.ForDto<Live2DExpressionOptions>(BuiltinEntryIds.Live2DExpression),
        DefaultPrimitiveEntryBase.ForDto<Live2DMotionOptions>(BuiltinEntryIds.Live2DMotion)
    ]);

    public static IEntryModule CreateAnimationsModule() => new DefaultEntryModule("animations",
    [
        DefaultPrimitiveEntryBase.ForDto<AnimationOptions>(BuiltinEntryIds.Animate),
        DefaultPrimitiveEntryBase.ForDto<TimelineOptions>(BuiltinEntryIds.PlayTimeline, arguments => BuiltinArgumentValidation.Validate(BuiltinEntryIds.PlayTimeline, arguments), validatePartialArguments: static _ => { }),
        DefaultPrimitiveEntryBase.ForDto<AnimationStopOptions>(BuiltinEntryIds.StopAnimation)
    ], compositeEntries:
    [
                DefaultCompositeEntryBase.ForDto<MaskPresetOptions>(BuiltinEntryIds.MaskPreset, VisualPresetCompiler.Mask, category: "Preset"),
        DefaultCompositeEntryBase.ForDto<FlashPresetOptions>(BuiltinEntryIds.FlashPreset, VisualPresetCompiler.Flash, category: "Preset"),
        DefaultCompositeEntryBase.ForDto<IdlePresetOptions>(BuiltinEntryIds.IdlePreset, VisualPresetCompiler.Idle, category: "Preset"),
        DefaultCompositeEntryBase.ForDto<MoodPresetOptions>(BuiltinEntryIds.MoodPreset, VisualPresetCompiler.Mood, category: "Preset"),
        DefaultCompositeEntryBase.ForDto<HeartbeatPresetOptions>(BuiltinEntryIds.HeartbeatPreset, VisualPresetCompiler.Heartbeat, category: "Preset"),
        DefaultCompositeEntryBase.ForDto<ParallaxPresetOptions>(BuiltinEntryIds.ParallaxPreset, VisualPresetCompiler.Parallax, category: "Preset"),
        DefaultCompositeEntryBase.ForDto<EmphasisPresetOptions>(BuiltinEntryIds.EmphasisPreset, (context, options) => VisualPresetCompiler.Emphasis(context, options, false), category: "Preset"),
        DefaultCompositeEntryBase.ForDto<EmphasisPresetOptions>(BuiltinEntryIds.EmphasisText, (context, options) => VisualPresetCompiler.Emphasis(context, options, true), category: "Preset"),
        DefaultCompositeEntryBase.ForDto<MotionPresetOptions>(BuiltinEntryIds.MotionPreset, VisualPresetCompiler.Motion, category: "Preset"),
        DefaultCompositeEntryBase.ForDto<ShakePresetOptions>(BuiltinEntryIds.ShakePreset, VisualPresetCompiler.Shake, category: "Preset"),
        DefaultCompositeEntryBase.ForDto<SpeedLinesPresetOptions>(BuiltinEntryIds.SpeedLinesPreset, VisualPresetCompiler.SpeedLines, category: "Preset"),
        DefaultCompositeEntryBase.ForDto<ImpactPresetOptions>(BuiltinEntryIds.ImpactPreset, VisualPresetCompiler.Impact, category: "Preset")
    ]);

    public static IEntryModule CreateAudioModule() => new DefaultEntryModule("audio",
    [
        DefaultPrimitiveEntryBase.ForDto<AudioDuckingOptions>(BuiltinEntryIds.DuckAudio),
        DefaultPrimitiveEntryBase.ForDto<AudioPlayOptions>(BuiltinEntryIds.PlayAudio),
        DefaultPrimitiveEntryBase.ForDto<AudioStopOptions>(BuiltinEntryIds.StopAudio),
        DefaultPrimitiveEntryBase.ForDto<AudioTrackOptions>(BuiltinEntryIds.PauseAudio),
        DefaultPrimitiveEntryBase.ForDto<AudioTrackOptions>(BuiltinEntryIds.ResumeAudio),
        DefaultPrimitiveEntryBase.ForDto<AudioTrackOptions>(BuiltinEntryIds.NextAudio),
        DefaultPrimitiveEntryBase.ForDto<AudioTrackOptions>(BuiltinEntryIds.ClearAudio),
        DefaultPrimitiveEntryBase.ForDto<AudioPlayOptions>(BuiltinEntryIds.EnqueueAudio),
        DefaultPrimitiveEntryBase.ForDto<AudioSEffectOptions>(BuiltinEntryIds.ApplyAudioSEffect),
        DefaultPrimitiveEntryBase.ForDto<AudioSEffectUpdateOptions>(BuiltinEntryIds.UpdateAudioSEffect),
        DefaultPrimitiveEntryBase.ForDto<AudioLevelOptions>(BuiltinEntryIds.SetAudioLevel),
        DefaultPrimitiveEntryBase.ForDto<AudioSEffectStopOptions>(BuiltinEntryIds.StopAudioSEffect, arguments => BuiltinArgumentValidation.Validate(BuiltinEntryIds.StopAudioSEffect, arguments))
    ]);

    public static IEntryModule CreateVideoModule() => new DefaultEntryModule("video",
    [
        DefaultPrimitiveEntryBase.ForDto<VideoPlayOptions>(BuiltinEntryIds.PlayVideo, arguments => BuiltinArgumentValidation.Validate(BuiltinEntryIds.PlayVideo, arguments), validatePartialArguments: static _ => { }),
        DefaultPrimitiveEntryBase.ForDto<VideoStopOptions>(BuiltinEntryIds.StopVideo)
    ]);

    public static IEntryModule CreateEffectsModule() => new DefaultEntryModule("effects",
    [
        DefaultPrimitiveEntryBase.ForDto<EffectApplyOptions>(BuiltinEntryIds.ApplyEffect),
        DefaultPrimitiveEntryBase.ForDto<InstanceIdOptions>(BuiltinEntryIds.StopEffect)
    ]);

    public static IEntryModule CreateParticlesModule() => new DefaultEntryModule("particles",
    [
        DefaultPrimitiveEntryBase.ForDto<ParticlePlayOptions>(BuiltinEntryIds.PlayParticleEmitter, arguments => BuiltinArgumentValidation.Validate(BuiltinEntryIds.PlayParticleEmitter, arguments), validatePartialArguments: static _ => { }),
        DefaultPrimitiveEntryBase.ForDto<ParticleStopOptions>(BuiltinEntryIds.StopParticleEmitter),
        DefaultPrimitiveEntryBase.ForDto<ParticleBurstOptions>(BuiltinEntryIds.BurstParticles, arguments => BuiltinArgumentValidation.Validate(BuiltinEntryIds.BurstParticles, arguments), validatePartialArguments: static _ => { })
    ]);

    public static IEntryModule CreateFlowModule() => new DefaultEntryModule("flow",
    [
        DefaultPrimitiveEntryBase.ForDto<WaitOptions>(BuiltinEntryIds.Wait)
    ]);

    public static IEntryModule CreateVariablesModule() => new DefaultEntryModule("variables",
    [
        DefaultPrimitiveEntryBase.ForDto<VariableSetOptions>(BuiltinEntryIds.SetVariable)
    ]);

    public static IEntryModule CreateCustomActionsModule() => new DefaultEntryModule("custom",
    [
        DefaultPrimitiveEntryBase.ForDto<CustomInvokeOptions>(BuiltinEntryIds.InvokeCustom, ValidateCustomAction,
            validatePartialArguments: arguments =>
            {
                if (arguments.TryGetProperty("action", out _)) ValidateCustomAction(arguments);
            })
    ]);

    private static void ValidateCustomAction(JsonElement arguments)
    {
        if (string.IsNullOrWhiteSpace(arguments.GetProperty("action").GetString()))
            throw new InvalidDataException("custom.invoke requires a nonblank 'action'.");
    }

    public static IEntryModule CreateGalleryModule() => new DefaultEntryModule("gallery",
    [
        DefaultPrimitiveEntryBase.ForDto<GalleryUnlockOptions>(BuiltinEntryIds.UnlockGallery)
    ]);

    public static IEntryModule CreateSteamModule() => new DefaultEntryModule("steam",
    [
        DefaultPrimitiveEntryBase.ForDto<AchievementUnlockOptions>(BuiltinEntryIds.UnlockAchievement, ValidateAchievement,
            validatePartialArguments: arguments =>
            {
                if (arguments.TryGetProperty("id", out _)) ValidateAchievement(arguments);
            })
    ]);

    private static void ValidateAchievement(JsonElement arguments)
    {
        if (string.IsNullOrWhiteSpace(arguments.GetProperty("id").GetString()))
            throw new InvalidDataException("achievement.unlock requires a nonblank 'id'.");
    }

    public static IEntryModule CreateTransitionsModule() =>
        new DefaultEntryModule("transitions", compositeEntries: BuiltinTransitionEntries.Definitions);

    public static IEntryModule CreateVoiceModule() => new DefaultEntryModule("voice", compositeEntries:
    [
        DefaultCompositeEntryBase.ForDto<TextVoiceOptions>(BuiltinEntryIds.TextVoice, VoiceTextEntrySupport.Text),
        DefaultCompositeEntryBase.ForDto<NvlVoiceOptions>(BuiltinEntryIds.AppendVoiceNvl, VoiceTextEntrySupport.Nvl)
    ]);

    private static DefaultPrimitiveEntryBase Reading<T>(string type)
        where T : IFieldDto, IFieldSchema<T>, new() => new(type,
            new DynamicParameterTable(T.Schema.Select(field => new DynamicParameterDescriptor(field))))
        { FieldDataType = typeof(T), IsReading = true };

}
