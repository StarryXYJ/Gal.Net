using System.Globalization;
using System.Text;
using GalNet.Contracts.Builtins;
using GalNet.Core.Assets;
using GalNet.Core.I18n;
using GalNet.Editor.Abstraction.Services;
using GalNet.Editor.Shared.Services;

namespace GalNet.Editor.Services;

public sealed record ResourceLocalizationAsset(string Id, string Path, string TypeId = "")
{
    public string DisplayName => Path;
}

public sealed record ResourceLocalizationCell(string Culture, string? AssetId, bool IsEditable,
    IReadOnlyList<ResourceLocalizationAsset> Assets);

public sealed record ResourceLocalizationRow(string AssetId, string Path, string TypeId, IReadOnlyList<ResourceLocalizationCell> Cells);
public sealed record ResourceLocalizationScanItem(string LogicalPath, string Status, string Details);
public sealed record ResourceLocalizationScanSuggestion(string LogicalPath, string BaseAssetId,
    string BaseCulture, IReadOnlyDictionary<string, string> Variants);
public sealed record ResourceLocalizationScanPreview(IReadOnlyList<ResourceLocalizationScanSuggestion> Suggestions,
    IReadOnlyList<ResourceLocalizationScanItem> Items)
{
    public bool HasChanges => Suggestions.Any(suggestion => suggestion.Variants.Count > 0);
}
public sealed record ResourceLocalizationSnapshot(IReadOnlyList<string> Languages,
    IReadOnlyList<ResourceLocalizationRow> Rows, IReadOnlyList<ResourceLocalizationAsset> Assets);

/// <summary>Edits the project resource catalog through the normal localization file/history path.</summary>
public sealed class ResourceLocalizationAuthoringService(IProjectContentSession content, LocalizationDocumentStore store,
    LocalizationAuthoringService authoring, IAssetManager assets, IProjectService projects)
{
    private const string CatalogPath = LocalizationJson.ResourceCatalogPath;
    private readonly SemaphoreSlim _writes = new(1, 1);
    public IProjectContentSession Content => content;

    public async Task<ResourceLocalizationSnapshot> ReadAsync(CancellationToken cancellationToken = default)
    {
        Active();
        var configuration = projects.Current!.Configuration.ReadDefaultOptions();
        var cultures = new List<string> { configuration.TargetLocale.Code };
        cultures.AddRange(configuration.AvailableLocales.Select(locale => locale.Code));
        var file = store.CaptureFile(CatalogPath);
        var catalog = ResourceAssetLocalizationCatalog.Parse(LocalizationJson.Decode(file.Data));
        cultures.AddRange(catalog.Entries.Select(entry => entry.BaseCulture));
        cultures.AddRange(catalog.Entries.SelectMany(entry => entry.Variants.Keys));
        var languages = cultures.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var gameFiles = await assets.GetFilesAsync(ct: cancellationToken);
        var options = gameFiles.Select(file => new ResourceLocalizationAsset(file.Id, file.Path.Replace('\\', '/'), file.TypeId))
            .OrderBy(asset => asset.Path, StringComparer.OrdinalIgnoreCase).ToArray();
        var emptyAsset = new ResourceLocalizationAsset("", "—");
        var optionById = options.ToDictionary(option => option.Id, StringComparer.OrdinalIgnoreCase);
        var rows = catalog.Entries.Select(entry => new ResourceLocalizationRow(entry.AssetId,
            optionById.GetValueOrDefault(entry.AssetId)?.Path ?? entry.AssetId,
            optionById.GetValueOrDefault(entry.AssetId)?.TypeId ?? "unknown",
            languages.Select(culture =>
            {
                var baseAsset = optionById.GetValueOrDefault(entry.AssetId);
                var sameTypeAssets = baseAsset is null ? [] : options.Where(option => option.TypeId.Equals(baseAsset.TypeId, StringComparison.OrdinalIgnoreCase)).ToArray();
                var selectableAssets = new[] { emptyAsset }.Concat(sameTypeAssets).ToArray();
                var assetId = culture.Equals(entry.BaseCulture, StringComparison.OrdinalIgnoreCase)
                    ? entry.AssetId : entry.Variants.GetValueOrDefault(culture);
                var cellAssets = assetId is not null && !sameTypeAssets.Any(option => option.Id.Equals(assetId, StringComparison.OrdinalIgnoreCase))
                    ? selectableAssets.Append(new ResourceLocalizationAsset(assetId, $"[missing] {assetId}", baseAsset?.TypeId ?? "unknown")).ToArray()
                    : selectableAssets;
                return new ResourceLocalizationCell(culture, assetId,
                    !culture.Equals(entry.BaseCulture, StringComparison.OrdinalIgnoreCase), cellAssets);
            }).ToArray()))
            .OrderBy(row => row.TypeId, StringComparer.OrdinalIgnoreCase)
            .ThenBy(row => row.Path, StringComparer.OrdinalIgnoreCase).ToArray();
        return new(languages, rows, options);
    }

    public async Task SetCellAsync(string baseAssetId, string cultureName, string? assetId,
        CancellationToken cancellationToken = default)
    {
        await _writes.WaitAsync(cancellationToken);
        try
        {
            Active();
            var culture = CultureInfo.GetCultureInfo(cultureName).Name;
            if (assetId?.Length == 0) assetId = null;
            var snapshot = await ReadAsync(cancellationToken);
            var row = snapshot.Rows.Single(item => item.AssetId.Equals(baseAssetId, StringComparison.OrdinalIgnoreCase));
            var cell = row.Cells.Single(item => item.Culture.Equals(culture, StringComparison.OrdinalIgnoreCase));
            if (!cell.IsEditable) throw new InvalidOperationException("The base resource cannot be replaced in its own culture column.");
            if (assetId is not null && !snapshot.Assets.Any(asset => asset.Id.Equals(assetId, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException($"Resource '{assetId}' is not available in the project.");
            if (assetId is not null)
            {
                var baseType = snapshot.Assets.Single(asset => asset.Id.Equals(baseAssetId, StringComparison.OrdinalIgnoreCase)).TypeId;
                var variantType = snapshot.Assets.Single(asset => asset.Id.Equals(assetId, StringComparison.OrdinalIgnoreCase)).TypeId;
                if (!baseType.Equals(variantType, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException($"Resource localization requires matching resource types. '{baseAssetId}' is '{baseType}' and '{assetId}' is '{variantType}'.");
            }
            await content.CommitDraftsAsync();
            var file = store.CaptureFile(CatalogPath);
            var catalog = ResourceAssetLocalizationCatalog.Parse(LocalizationJson.Decode(file.Data));
            var entries = catalog.Entries.ToDictionary(entry => entry.AssetId, StringComparer.OrdinalIgnoreCase);
            if (!entries.TryGetValue(baseAssetId, out var current)) throw new InvalidOperationException("The resource localization row no longer exists.");
            var variants = new Dictionary<string, string>(current.Variants, StringComparer.OrdinalIgnoreCase);
            if (assetId is null) variants.Remove(culture);
            else variants[culture] = assetId;
            entries[baseAssetId] = new(current.AssetId, current.BaseCulture, variants);
            var after = new ResourceAssetLocalizationCatalog(entries.Values).ToJson();
            await authoring.ApplyAsync(store.Prepare(new LocalizationFilePatch(file, Encoding.UTF8.GetBytes(after))),
                $"{row.Path} · {culture}", "History.GameText");
        }
        finally { _writes.Release(); }
    }

    public async Task<ResourceLocalizationScanPreview> ScanAsync(CancellationToken cancellationToken = default)
    {
        Active();
        var baseCulture = projects.Current!.Configuration.ReadDefaultOptions().TargetLocale.Code;
        var snapshot = await ReadAsync(cancellationToken);
        var fileGroups = new Dictionary<(string TypeId, string LogicalPath), Dictionary<string, List<ResourceLocalizationAsset>>>();
        foreach (var asset in snapshot.Assets)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var tagged = ResourceLocalizationFileNameScanner.Identify(asset.Path);
            var culture = tagged.Culture ?? baseCulture;
            var group = (asset.TypeId, tagged.LogicalPath);
            if (!fileGroups.TryGetValue(group, out var byCulture)) fileGroups.Add(group, byCulture = new(StringComparer.OrdinalIgnoreCase));
            if (!byCulture.TryGetValue(culture, out var candidates)) byCulture.Add(culture, candidates = []);
            candidates.Add(asset);
        }

        var catalog = ResourceAssetLocalizationCatalog.Parse(LocalizationJson.Decode(store.CaptureFile(CatalogPath).Data));
        var entries = catalog.Entries.ToDictionary(entry => entry.AssetId, StringComparer.OrdinalIgnoreCase);
        var suggestions = new List<ResourceLocalizationScanSuggestion>();
        var items = new List<ResourceLocalizationScanItem>();
        foreach (var (group, byCulture) in fileGroups.OrderBy(group => group.Key.TypeId, StringComparer.OrdinalIgnoreCase)
                     .ThenBy(group => group.Key.LogicalPath, StringComparer.OrdinalIgnoreCase))
        {
            var logicalPath = $"{group.TypeId}: {group.LogicalPath}";
            var baseCandidates = byCulture.GetValueOrDefault(baseCulture) ?? [];
            if (baseCandidates.Count != 1)
            {
                items.Add(new(logicalPath, baseCandidates.Count == 0 ? "missing-base" : "ambiguous-base",
                    baseCandidates.Count == 0 ? $"No '{baseCulture}' base resource was found." : $"Multiple '{baseCulture}' base resources match this name."));
                continue;
            }

            var baseAsset = baseCandidates[0];
            var missing = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var ambiguous = new List<string>();
            entries.TryGetValue(baseAsset.Id, out var existing);
            foreach (var (culture, candidates) in byCulture)
            {
                if (culture.Equals(baseCulture, StringComparison.OrdinalIgnoreCase)) continue;
                if (candidates.Count != 1) { ambiguous.Add(culture); continue; }
                if (existing?.Variants.ContainsKey(culture) == true) continue;
                missing[culture] = candidates[0].Id;
            }
            if (missing.Count > 0) suggestions.Add(new(logicalPath, baseAsset.Id, baseCulture, missing));
            if (ambiguous.Count > 0)
                items.Add(new(logicalPath, "ambiguous-variant", "Multiple candidate files match " + string.Join(", ", ambiguous.Order(StringComparer.OrdinalIgnoreCase)) + "."));
            if (missing.Count == 0 && ambiguous.Count == 0) items.Add(new(logicalPath, "complete", "No empty language cells were found."));
        }
        return new(suggestions, items);
    }

    public async Task ApplyScanAsync(ResourceLocalizationScanPreview preview, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(preview);
        await _writes.WaitAsync(cancellationToken);
        try
        {
            Active();
            var currentBaseCulture = projects.Current!.Configuration.ReadDefaultOptions().TargetLocale.Code;
            if (!currentBaseCulture.Equals(preview.Suggestions.FirstOrDefault()?.BaseCulture, StringComparison.OrdinalIgnoreCase)
                && preview.Suggestions.Count > 0)
                throw new InvalidOperationException("The project default language changed after the scan. Scan again before applying suggestions.");
            await content.CommitDraftsAsync();
            var file = store.CaptureFile(CatalogPath);
            var catalog = ResourceAssetLocalizationCatalog.Parse(LocalizationJson.Decode(file.Data));
            var available = (await assets.GetFilesAsync(ct: cancellationToken)).ToDictionary(item => item.Id, StringComparer.OrdinalIgnoreCase);
            var entries = catalog.Entries.ToDictionary(entry => entry.AssetId, StringComparer.OrdinalIgnoreCase);
            foreach (var suggestion in preview.Suggestions)
            {
                if (!available.TryGetValue(suggestion.BaseAssetId, out var baseFile)) continue;
                if (!entries.TryGetValue(suggestion.BaseAssetId, out var entry))
                    entry = new(suggestion.BaseAssetId, suggestion.BaseCulture, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));
                var variants = new Dictionary<string, string>(entry.Variants, StringComparer.OrdinalIgnoreCase);
                foreach (var (culture, id) in suggestion.Variants)
                {
                    if (culture.Equals(entry.BaseCulture, StringComparison.OrdinalIgnoreCase) || variants.ContainsKey(culture)) continue;
                    if (available.TryGetValue(id, out var variantFile) && variantFile.TypeId.Equals(baseFile.TypeId, StringComparison.OrdinalIgnoreCase)) variants.Add(culture, id);
                }
                entries[suggestion.BaseAssetId] = entry with { Variants = variants };
            }
            var after = new ResourceAssetLocalizationCatalog(entries.Values).ToJson();
            if (after == LocalizationJson.Decode(file.Data)) return;
            await authoring.ApplyAsync(store.Prepare(new LocalizationFilePatch(file, Encoding.UTF8.GetBytes(after))),
                "Resource scan", "History.GameText");
        }
        finally { _writes.Release(); }
    }

    private void Active()
    {
        if (projects.Current is null || content.RepairRequired) throw new InvalidOperationException("Resource localization is unavailable without an editable project.");
    }
}

public sealed record ResourceLocalizationFileIdentity(string LogicalPath, string? Culture);

public static class ResourceLocalizationFileNameScanner
{
    public static ResourceLocalizationFileIdentity Identify(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var parts = path.Replace('\\', '/').Split('/');
        var directoryCulture = (string?)null;
        var logicalParts = new List<string>(parts.Length);
        foreach (var part in parts[..^1])
        {
            if (TryCulture(part, out var culture))
            {
                directoryCulture ??= culture;
                continue;
            }
            logicalParts.Add(part);
        }

        var fileName = parts[^1];
        var extension = Path.GetExtension(fileName);
        var stem = Path.GetFileNameWithoutExtension(fileName);
        var marker = stem.LastIndexOf('.');
        string? suffixCulture = null;
        if (marker > 0 && TryCulture(stem[(marker + 1)..], out var parsed))
        {
            suffixCulture = parsed;
            stem = stem[..marker];
        }
        logicalParts.Add(stem + extension);
        return new(string.Join('/', logicalParts), suffixCulture ?? directoryCulture);
    }

    private static bool TryCulture(string candidate, out string cultureName)
    {
        try
        {
            cultureName = CultureInfo.GetCultureInfo(candidate).Name;
            return cultureName.Length > 0;
        }
        catch (CultureNotFoundException) { cultureName = ""; return false; }
    }
}
