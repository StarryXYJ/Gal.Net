using System.Text.Json;
using GalNet.Core.Assets;

namespace GalNet.Assets.Live2D;

public sealed class Live2DResourceException(string message, Exception? inner = null) : IOException(message, inner);

/// <summary>Compiles model file references into resource identities without changing the model JSON.</summary>
internal static class Live2DAssetCompiler
{
    private static readonly HashSet<string> ReferenceFields = new(StringComparer.Ordinal)
    {
        "Moc", "Textures", "Physics", "Pose", "DisplayInfo", "UserData", "Expressions", "Motions"
    };

    public static async Task CompileAsync(Dictionary<string, IGameFile> assets, AssetMetaCodec codec, CancellationToken ct)
    {
        foreach (var original in assets.Values.Where(file => file.TypeId == "live2d").ToArray())
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var bytes = await original.ReadAllBytesAsync(ct).ConfigureAwait(false);
                var paths = ReadReferences(original.Path, bytes);
                var entries = new Dictionary<string, AssetFileSetEntry>(StringComparer.OrdinalIgnoreCase)
                {
                    [original.Path] = new(original.Path, original.Id)
                };
                foreach (var path in paths)
                {
                    ct.ThrowIfCancellationRequested();
                    if (!assets.TryGetValue(path, out var dependency))
                        throw new InvalidDataException($"Referenced file '{path}' has no resource metadata or does not exist.");
                    if (dependency.Id.Equals(original.Id, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("The model cannot reference its own entry file.");
                    entries.TryAdd(path, new(path, dependency.Id));
                }
                var meta = codec.Deserialize(codec.Serialize(original.Metadata)) as AssetFileSetMeta
                    ?? throw new InvalidDataException("Live2D metadata must be a file-set metadata object.");
                meta.Files = entries.Values.OrderBy(entry => entry.Path, StringComparer.Ordinal).ToList();
                meta.Dependencies = entries.Values.Where(entry => !entry.AssetId.Equals(original.Id, StringComparison.OrdinalIgnoreCase))
                    .Select(entry => entry.AssetId).Distinct(StringComparer.OrdinalIgnoreCase)
                    .Order(StringComparer.Ordinal).Select(id => new AssetDependency(id)).ToList();
                meta.DependenciesComplete = true;
                assets[original.Path] = new GameFile(original.Id, original.Path, original.TypeId, meta, bytes);
            }
            catch (Exception error) when (error is JsonException or IOException or InvalidDataException or ArgumentException)
            {
                throw new Live2DResourceException($"Invalid Live2D model '{original.Path}': {error.Message}", error);
            }
        }
    }

    internal static IReadOnlyList<string> ReadReferences(string entryPath, ReadOnlyMemory<byte> bytes)
    {
        using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions { AllowDuplicateProperties = false });
        if (document.RootElement.ValueKind != JsonValueKind.Object ||
            !document.RootElement.TryGetProperty("FileReferences", out var references) || references.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("FileReferences must be an object.");
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var field in references.EnumerateObject())
            if (!ReferenceFields.Contains(field.Name)) throw new InvalidDataException($"Unknown FileReferences field '{field.Name}'.");
        AddRequired(references, "Moc");
        if (!references.TryGetProperty("Textures", out var textures) || textures.ValueKind != JsonValueKind.Array || textures.GetArrayLength() == 0)
            throw new InvalidDataException("At least one texture is required.");
        foreach (var texture in textures.EnumerateArray()) AddPath(texture);
        foreach (var name in new[] { "Physics", "Pose", "DisplayInfo", "UserData" })
            if (references.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null) AddPath(value);
        if (references.TryGetProperty("Expressions", out var expressions))
        {
            if (expressions.ValueKind != JsonValueKind.Array) throw new InvalidDataException("Expressions must be an array.");
            foreach (var expression in expressions.EnumerateArray()) AddRequired(expression, "File");
        }
        if (references.TryGetProperty("Motions", out var motions))
        {
            if (motions.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Motions must be an object.");
            foreach (var group in motions.EnumerateObject())
            {
                if (group.Value.ValueKind != JsonValueKind.Array) throw new InvalidDataException($"Motion group '{group.Name}' must be an array.");
                foreach (var motion in group.Value.EnumerateArray())
                {
                    AddRequired(motion, "File");
                    if (motion.TryGetProperty("Sound", out var sound) && sound.ValueKind != JsonValueKind.Null) AddPath(sound);
                }
            }
        }
        return paths.Order(StringComparer.Ordinal).ToArray();

        void AddRequired(JsonElement parent, string name)
        {
            if (parent.ValueKind != JsonValueKind.Object || !parent.TryGetProperty(name, out var value))
                throw new InvalidDataException($"'{name}' is required.");
            AddPath(value);
        }
        void AddPath(JsonElement value)
        {
            if (value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(value.GetString()))
                throw new InvalidDataException("Referenced paths must be non-empty strings.");
            var relative = value.GetString()!;
            if (relative.IndexOfAny(['\0', ':']) >= 0 || relative.StartsWith('/') || relative.StartsWith('\\'))
                throw new InvalidDataException($"Referenced path '{relative}' must be relative.");
            paths.Add(Variants.LocalAssetCompiler.ResolveFolder(entryPath, relative));
        }
    }
}
