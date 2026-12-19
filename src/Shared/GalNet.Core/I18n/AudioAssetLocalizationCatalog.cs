using System.Globalization;
using System.Text.Json;

namespace GalNet.Core.I18n;

/// <summary>Explicit locale-to-asset mappings for logical audio resources.</summary>
public sealed class AudioAssetLocalizationCatalog
{
    private readonly IReadOnlyDictionary<string, AudioAssetLocalizationEntry> _entries;

    public static AudioAssetLocalizationCatalog Empty { get; } = new([]);

    public IReadOnlyCollection<AudioAssetLocalizationEntry> Entries => _entries.Values.ToArray();

    public AudioAssetLocalizationCatalog(IEnumerable<AudioAssetLocalizationEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var values = new Dictionary<string, AudioAssetLocalizationEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in entries)
        {
            ArgumentNullException.ThrowIfNull(entry);
            ArgumentException.ThrowIfNullOrWhiteSpace(entry.AssetId);
            var baseCulture = CultureInfo.GetCultureInfo(entry.BaseCulture).Name;
            if (baseCulture.Length == 0) throw new ArgumentException("Audio resource base culture cannot be invariant.", nameof(entries));
            var variants = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (cultureName, assetId) in entry.Variants)
            {
                var culture = CultureInfo.GetCultureInfo(cultureName);
                if (culture.Name.Length == 0) throw new ArgumentException("Audio resource cultures cannot be invariant.", nameof(entries));
                if (culture.Name.Equals(baseCulture, StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException($"Audio resource '{entry.AssetId}' cannot map its base culture '{culture.Name}'.", nameof(entries));
                ArgumentException.ThrowIfNullOrWhiteSpace(assetId);
                if (!variants.TryAdd(culture.Name, assetId)) throw new ArgumentException($"Duplicate audio resource culture '{culture.Name}'.", nameof(entries));
            }
            if (!values.TryAdd(entry.AssetId, new(entry.AssetId, baseCulture, variants)))
                throw new ArgumentException($"Duplicate logical audio resource '{entry.AssetId}'.", nameof(entries));
        }
        _entries = values;
    }

    public string ResolveAssetId(string assetId, string cultureName, string defaultCulture)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(assetId);
        if (!_entries.TryGetValue(assetId, out var entry)) return assetId;
        foreach (var culture in FallbackCultures(cultureName, defaultCulture))
            if (entry.Variants.TryGetValue(culture, out var variant)) return variant;
        return entry.AssetId;
    }

    public void ValidateResources(IEnumerable<(string Id, string TypeId)> resources)
    {
        ArgumentNullException.ThrowIfNull(resources);
        var types = resources.ToDictionary(resource => resource.Id, resource => resource.TypeId, StringComparer.OrdinalIgnoreCase);
        foreach (var entry in _entries.Values)
        {
            RequireAudio(entry.AssetId);
            foreach (var (culture, variant) in entry.Variants)
            {
                if (culture.Equals(entry.BaseCulture, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException($"Audio resource '{entry.AssetId}' cannot map its base culture '{culture}'.");
                RequireAudio(variant);
            }
        }

        void RequireAudio(string id)
        {
            if (!types.TryGetValue(id, out var type)) throw new InvalidDataException($"Audio localization references missing resource '{id}'.");
            if (!type.Equals("audio", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Audio localization resource '{id}' has type '{type}', expected 'audio'.");
        }
    }

    public static AudioAssetLocalizationCatalog Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        EnsureUniqueProperties(root);
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("version", out var version)
            || version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var versionNumber) || versionNumber != 1
            || !root.TryGetProperty("entries", out var entries) || entries.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("Invalid audio localization catalog.");
        if (root.EnumerateObject().Any(property => property.Name is not ("version" or "entries")))
            throw new InvalidDataException("Unexpected audio localization catalog property.");

        var result = new List<AudioAssetLocalizationEntry>();
        foreach (var item in entries.EnumerateArray())
        {
            EnsureUniqueProperties(item);
            if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("assetId", out var idElement)
                || idElement.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(idElement.GetString())
                || !item.TryGetProperty("baseCulture", out var baseCultureElement) || baseCultureElement.ValueKind != JsonValueKind.String
                || !item.TryGetProperty("variants", out var variantsElement) || variantsElement.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("Invalid audio localization entry.");
            if (item.EnumerateObject().Any(property => property.Name is not ("assetId" or "baseCulture" or "variants")))
                throw new InvalidDataException("Unexpected audio localization entry property.");

            var variants = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var variant in variantsElement.EnumerateObject())
            {
                if (variant.Value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(variant.Value.GetString())
                    || !variants.TryAdd(variant.Name, variant.Value.GetString()!))
                    throw new InvalidDataException($"Invalid or duplicate audio localization culture '{variant.Name}'.");
            }
            try { result.Add(new(idElement.GetString()!, CultureInfo.GetCultureInfo(baseCultureElement.GetString()!).Name, variants)); }
            catch (ArgumentException error)
            { throw new InvalidDataException("Invalid audio localization culture.", error); }
        }
        try { return new(result); }
        catch (ArgumentException error) { throw new InvalidDataException("Invalid audio localization catalog.", error); }
    }

    public string ToJson()
    {
        var document = new CatalogDocument(1, _entries.Values.OrderBy(entry => entry.AssetId, StringComparer.OrdinalIgnoreCase)
            .Select(entry => new EntryDocument(entry.AssetId, entry.BaseCulture,
                entry.Variants.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.OrdinalIgnoreCase))).ToArray());
        return JsonSerializer.Serialize(document, new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true });
    }

    private static IEnumerable<string> FallbackCultures(string cultureName, string defaultCulture)
    {
        foreach (var culture in Chain(cultureName)) yield return culture;
        foreach (var culture in Chain(defaultCulture)) yield return culture;
    }

    private static IEnumerable<string> Chain(string cultureName)
    {
        var culture = CultureInfo.GetCultureInfo(cultureName);
        while (culture.Name.Length > 0)
        {
            yield return culture.Name;
            culture = culture.Parent;
        }
    }

    private static void EnsureUniqueProperties(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var property in element.EnumerateObject())
            {
                if (!names.Add(property.Name)) throw new InvalidDataException($"Duplicate audio localization property '{property.Name}'.");
                EnsureUniqueProperties(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (var item in element.EnumerateArray()) EnsureUniqueProperties(item);
    }

    private sealed record CatalogDocument(int Version, EntryDocument[] Entries);
    private sealed record EntryDocument(string AssetId, string BaseCulture, Dictionary<string, string> Variants);
}

public sealed record AudioAssetLocalizationEntry(string AssetId, string BaseCulture, IReadOnlyDictionary<string, string> Variants);
