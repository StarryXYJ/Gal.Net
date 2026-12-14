using System.Text.Json.Serialization;
using GalNet.Core.Serialization;

namespace GalNet.Avalonia.GameHost.Settings;

internal static class PlayerSettingsJson
{
    public static System.Text.Json.JsonSerializerOptions Options { get; } =
        JsonMetadata.CreateOptions(resolver: PlayerSettingsJsonContext.Default);
}

[JsonSourceGenerationOptions(GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(FontSizePreset))]
[JsonSerializable(typeof(GalNet.Presentation.Abstractions.Application.PlayerDisplayMode))]
[JsonSerializable(typeof(GalNet.Presentation.Abstractions.Application.PlayerWindowSize))]
internal sealed partial class PlayerSettingsJsonContext : JsonSerializerContext;
