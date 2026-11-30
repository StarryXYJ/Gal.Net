using System.Text.Json;
using GalNet.Contracts.Builtins;
using GalNet.Core.Serialization;

namespace GalNet.Primitives.Builtins;

internal static class Arguments
{
    internal static readonly JsonSerializerOptions JsonOptions = BuiltinJson.CreateOptions(new()
    {
        PropertyNameCaseInsensitive = true,
    }, stringEnums: true);

    public static string RawJson(JsonElement value, string fallback = "{}") =>
        value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined ? fallback : value.GetRawText();

    public static T? Json<T>(JsonElement value)
    {
        if (value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined) return default;
        return JsonCodec.Deserialize<T>(value, JsonOptions);
    }
}
