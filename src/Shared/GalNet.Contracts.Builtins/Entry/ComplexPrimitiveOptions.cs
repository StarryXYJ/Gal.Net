using System.Text.Json;
using System.Text.Json.Serialization;
using GalNet.Contracts.Builtins.Audio;
using GalNet.Contracts.Builtins.Scene;
using GalNet.Core.Parameters;

namespace GalNet.Contracts.Builtins;

[GenerateFieldSchema]
public partial class LayerShowOptions
{
    [Common, Field(0, AllowNull = true, EditorId = ValueEditorIds.Text)] public string? HandleId { get; set; }
    [Common, Field(1, AllowNull = true, EditorId = "entry.imageasset", ResourceTypeId = "sprite")] public string? AssetId { get; set; }
    [Field(2, EditorId = ValueEditorIds.Json, StructureType = typeof(GalNet.Contracts.Builtins.Scene.FlipbookDefinition), StructureIgnoresCase = true, StructureUsesFieldIds = true)] public JsonElement Flipbook { get; set; }
    [Field(3, DefaultJson = "{}", EditorId = ValueEditorIds.Json, StructureType = typeof(GalNet.Contracts.Builtins.Scene.LayerTransform), StructureIgnoresCase = true)] public JsonElement Transform { get; set; }
    [Field(4, EditorId = ValueEditorIds.Numeric)] public float Z { get; set; } = 0;
    [Field(5, EditorId = ValueEditorIds.Numeric)] public float Opacity { get; set; } = 1;
    [Field(6, AllowNull = true, EditorId = ValueEditorIds.Choice), JsonConverter(typeof(StringEnumValueConverter<LayerDisplayMode>))]
    public LayerDisplayMode? DisplayMode { get; set; } = LayerDisplayMode.Native;
}

[GenerateFieldSchema]
public partial class Live2DShowOptions
{
    [Common, Field(0, Required = true, AllowNull = false, EditorId = ValueEditorIds.Text)] public string HandleId { get; set; } = "";
    [Common, Field(1, Required = true, AllowNull = false, EditorId = "entry.live2dasset", ResourceTypeId = "live2d")] public string AssetId { get; set; } = "";
    [Field(2, DefaultJson = "{}", EditorId = ValueEditorIds.Json, StructureType = typeof(LayerTransform), StructureIgnoresCase = true)] public JsonElement Transform { get; set; }
    [Field(3, EditorId = ValueEditorIds.Numeric)] public float Z { get; set; }
    [Field(4, Minimum = 0, Maximum = 1, EditorId = ValueEditorIds.Numeric)] public float Opacity { get; set; } = 1;
    [Field(5, AllowNull = true, EditorId = ValueEditorIds.Choice), JsonConverter(typeof(StringEnumValueConverter<LayerDisplayMode>))] public LayerDisplayMode? DisplayMode { get; set; } = LayerDisplayMode.Native;
}

[GenerateFieldSchema]
public partial class Live2DExpressionOptions
{
    [Common, Field(0, Required = true, AllowNull = false, EditorId = ValueEditorIds.Text)] public string HandleId { get; set; } = "";
    [Common, Field(1, Required = true, AllowNull = false, EditorId = ValueEditorIds.Text)] public string Expression { get; set; } = "";
}

[GenerateFieldSchema]
public partial class Live2DMotionOptions
{
    [Common, Field(0, Required = true, AllowNull = false, EditorId = ValueEditorIds.Text)] public string HandleId { get; set; } = "";
    [Common, Field(1, Required = true, AllowNull = false, EditorId = ValueEditorIds.Text)] public string Group { get; set; } = "";
    [Field(2, Minimum = 0, EditorId = ValueEditorIds.Numeric)] public int Index { get; set; }
}

[GenerateFieldSchema]
public partial class LayerColorOptions
{
    [Field(5)] public bool Overlay { get; set; }
    [Common, Field(0, AllowNull = true, EditorId = ValueEditorIds.Text)] public string? HandleId { get; set; }
    [Common, Field(1, AllowNull = true, EditorId = ValueEditorIds.Text)] public string? Color { get; set; }
    [Field(2, DefaultJson = "{}", EditorId = ValueEditorIds.Json, StructureType = typeof(GalNet.Contracts.Builtins.Scene.LayerTransform), StructureIgnoresCase = true)] public JsonElement Transform { get; set; }
    [Field(3, EditorId = ValueEditorIds.Numeric)] public float Z { get; set; } = 1000;
    [Field(4, EditorId = ValueEditorIds.Numeric)] public float Opacity { get; set; } = 1;
}

[GenerateFieldSchema]
public partial class LayerMoveOptions
{
    [Common, Field(0, AllowNull = true, EditorId = ValueEditorIds.Text)] public string? HandleId { get; set; }
    [Field(1, DefaultJson = "{}", EditorId = ValueEditorIds.Json, StructureType = typeof(GalNet.Contracts.Builtins.Scene.LayerTransform), StructureIgnoresCase = true)] public JsonElement Transform { get; set; }
    [Field(2, EditorId = ValueEditorIds.Numeric)] public float Z { get; set; } = 0;
    [Common, Field(3, Minimum = 0, EditorId = ValueEditorIds.Numeric)] public float Duration { get; set; } = 0.5f;
}

[GenerateFieldSchema]
public partial class AnimationOptions
{
    [Field(0, AllowNull = true, EditorId = ValueEditorIds.Text)] public string? PlaybackHandleId { get; set; }
    [Common, Field(1, AllowNull = true, EditorId = ValueEditorIds.Text)] public string? HandleId { get; set; }
    [Field(2, AllowNull = true, EditorId = ValueEditorIds.Choice)]
    [Common]
    public string? Property { get; set; }
    [Common, Field(3, EditorId = ValueEditorIds.Numeric)] public float From { get; set; }
    [Common, Field(4, EditorId = ValueEditorIds.Numeric)] public float To { get; set; }
    [Common, Field(5, Minimum = 0, EditorId = ValueEditorIds.Numeric)] public float Duration { get; set; } = 0.25f;
    [Field(6, AllowNull = true, EditorId = ValueEditorIds.Choice), JsonConverter(typeof(StringEnumValueConverter<BuiltinAnimationCurve>))]
    public BuiltinAnimationCurve? Curve { get; set; } = BuiltinAnimationCurve.Linear;
    [Field(7, AllowNull = true, Choices = new[] { "false", "true" }, EditorId = ValueEditorIds.Choice), JsonConverter(typeof(StringBooleanValueConverter))]
    public bool? Blocking { get; set; } = false;
    [Field(8, AllowNull = true, Choices = new[] { "false", "true" }, EditorId = ValueEditorIds.Choice), JsonConverter(typeof(StringBooleanValueConverter))]
    public bool? Skippable { get; set; } = false;
    [Field(9, AllowNull = true, EditorId = ValueEditorIds.Text)] public string? BatchId { get; set; }
    [Field(10, AllowNull = true, EditorId = ValueEditorIds.Choice), JsonConverter(typeof(StringEnumValueConverter<AnimationLoopMode>))]
    public AnimationLoopMode? LoopMode { get; set; } = AnimationLoopMode.Once;
    [Field(11, AllowNull = true, EditorId = ValueEditorIds.Choice), JsonConverter(typeof(StringEnumValueConverter<AnimationBlendMode>))]
    public AnimationBlendMode? BlendMode { get; set; } = AnimationBlendMode.Replace;
}

[GenerateFieldSchema]
public partial class TimelineOptions
{
    [Common, Field(0, EditorId = ValueEditorIds.Json)] public JsonElement Timeline { get; set; }
    [Field(1, AllowNull = true, EditorId = ValueEditorIds.Text)] public string? BatchId { get; set; }
}

[GenerateFieldSchema]
public partial class AudioPlayOptions
{
    public AudioPlayOptions() => TrackId = "";
    [Common, Field(0, Required = true, AllowNull = false, EditorId = ValueEditorIds.Text)] public string TrackId { get; set; }
    [Common, Field(1, AllowNull = true, EditorId = "entry.audioasset", ResourceTypeId = "audio")] public string? Asset { get; set; }
    [Common, Field(9, EditorId = ValueEditorIds.Toggle)] public bool AnnounceName { get; set; }
    [Field(2, EditorId = ValueEditorIds.Numeric)] public float Gain { get; set; } = 1;
    [Field(3, AllowNull = true, EditorId = ValueEditorIds.Choice), JsonConverter(typeof(AudioPlacementValueConverter))]
    public AudioPlacement? Placement { get; set; } = AudioPlacement.Enqueue;
    [Field(4, Minimum = 0, EditorId = ValueEditorIds.Numeric)] public float FadeIn { get; set; } = 0;
    [Field(5, AllowNull = true, EditorId = ValueEditorIds.Choice), JsonConverter(typeof(StringBooleanValueConverter))]
    public bool? AutoBlocking { get; set; } = false;
    [Field(6, Minimum = 0, EditorId = ValueEditorIds.Numeric)] public int LoopCount { get; set; } = 1;
    [Field(7, EditorId = ValueEditorIds.Choice), JsonConverter(typeof(AudioCompletionValueConverter))]
    public AudioCompletion Completion { get; set; } = AudioCompletion.Discard;
    [Field(8, Minimum = 0, EditorId = ValueEditorIds.Numeric)] public float FadeOut { get; set; } = 0;
}

public sealed class AudioPlacementValueConverter() : StringEnumValueConverter<AudioPlacement>(JsonNamingPolicy.CamelCase);
public sealed class AudioCompletionValueConverter() : StringEnumValueConverter<AudioCompletion>(JsonNamingPolicy.CamelCase);

[GenerateFieldSchema]
public partial class AudioSEffectOptions
{
    public AudioSEffectOptions() => TargetId = "";
    [Common, Field(1, Required = true, AllowNull = false, EditorId = ValueEditorIds.Text)] public string TargetId { get; set; }
    [Field(4, AllowNull = true, EditorId = ValueEditorIds.Text)] public string? InstanceId { get; set; }
    [Common, Field(2, AllowNull = true, EditorId = ValueEditorIds.Choice)] public string? Id { get; set; }
    [Common, Field(3, DefaultJson = "{}", EditorId = ValueEditorIds.Json)] public JsonElement Parameters { get; set; }
    [Common, Field(0, EditorId = ValueEditorIds.Choice), JsonConverter(typeof(AudioTargetScopeValueConverter))] public SEffectScope Scope { get; set; } = SEffectScope.Track;
}

public sealed class AudioTargetScopeValueConverter() : StringEnumValueConverter<SEffectScope>(JsonNamingPolicy.CamelCase);

[GenerateFieldSchema]
public partial class AudioLevelOptions
{
    public AudioLevelOptions() => TargetId = "";
    [Common, Field(0, Required = true, AllowNull = false, EditorId = ValueEditorIds.Text)] public string TargetId { get; set; }
    [Field(1, EditorId = ValueEditorIds.Choice), JsonConverter(typeof(AudioTargetScopeValueConverter))] public SEffectScope Scope { get; set; } = SEffectScope.Track;
    [Field(2, Minimum = 0, Maximum = 1, EditorId = ValueEditorIds.Slider, Step = .01)] public float Gain { get; set; } = 1;
    [Field(3, EditorId = ValueEditorIds.Choice)] public bool Muted { get; set; }
}

[GenerateFieldSchema]
public partial class VideoPlayOptions
{
    [Common, Field(0, AllowNull = true, EditorId = "entry.videoasset", ResourceTypeId = "video")] public string? Asset { get; set; }
    [Common, Field(1, AllowNull = true, EditorId = ValueEditorIds.Text)] public string? HandleId { get; set; } = "video";
    [Field(2, AllowNull = true, EditorId = ValueEditorIds.Choice), JsonConverter(typeof(StringBooleanValueConverter))]
    public bool? Blocking { get; set; } = true;
    [Field(3, DefaultJson = "[]", EditorId = ValueEditorIds.Json)] public JsonElement SkipPoints { get; set; }
    [Field(4, DefaultJson = "{}", EditorId = ValueEditorIds.Json, StructureType = typeof(GalNet.Contracts.Builtins.Scene.LayerTransform), StructureIgnoresCase = true)] public JsonElement Transform { get; set; }
    [Field(5, EditorId = ValueEditorIds.Numeric)] public float Z { get; set; } = 0;
    [Field(6, EditorId = ValueEditorIds.Numeric)] public float Opacity { get; set; } = 1;
    [Field(7, AllowNull = true, EditorId = ValueEditorIds.Choice), JsonConverter(typeof(StringEnumValueConverter<LayerDisplayMode>))]
    public LayerDisplayMode? DisplayMode { get; set; } = LayerDisplayMode.Uniform;
}

[GenerateFieldSchema]
public partial class EffectApplyOptions
{
    [Field(6)] public bool EnsureOnly { get; set; }
    [Common, Field(0, AllowNull = true, EditorId = "entry.effectprogramasset", ResourceTypeId = "effect-program")] public string? Program { get; set; } = "";
    [Field(1, AllowNull = true, EditorId = ValueEditorIds.Text)] public string? Id { get; set; } = "";
    [Field(2, AllowNull = true, EditorId = ValueEditorIds.Text)] public string? InstanceId { get; set; }
    [Common, Field(3, AllowNull = true, EditorId = ValueEditorIds.Text)] public string? TargetHandleId { get; set; } = "";
    [Field(4, EditorId = ValueEditorIds.Numeric)] public int Order { get; set; } = 0;
    [Field(5, DefaultJson = "{}", EditorId = ValueEditorIds.Json)] public JsonElement Parameters { get; set; }
}

[GenerateFieldSchema]
public partial class ParticlePlayOptions
{
    [Field(0, AllowNull = true, EditorId = ValueEditorIds.Text)] public string? InstanceId { get; set; }
    [Field(1, EditorId = ValueEditorIds.Numeric)] public float Z { get; set; } = 100;
    [Field(2, DefaultJson = "{}", EditorId = ValueEditorIds.Json)] public JsonElement Parameters { get; set; }
}

[GenerateFieldSchema]
public partial class ParticleBurstOptions
{
    [Field(0, Minimum = 1, EditorId = ValueEditorIds.Numeric)] public int Count { get; set; } = 1;
    [Field(1, EditorId = ValueEditorIds.Numeric)] public float Z { get; set; } = 100;
    [Field(2, DefaultJson = "{}", EditorId = ValueEditorIds.Json)] public JsonElement Parameters { get; set; }
}

[GenerateFieldSchema]
public partial class ParticleStopOptions
{
    [Field(0, AllowNull = true, EditorId = ValueEditorIds.Text)] public string? InstanceId { get; set; }
    /// <summary>Remove existing particles immediately instead of allowing them to drain.</summary>
    [Field(1)] public bool Clear { get; set; }
}
