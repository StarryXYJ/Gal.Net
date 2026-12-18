using System.Globalization;
using System.Text;
using GalNet.Contracts.Builtins;
using GalNet.Core.Assets;
using GalNet.Core.I18n;
using GalNet.Editor.Abstraction.Services;
using GalNet.Editor.Shared.Services;

namespace GalNet.Editor.Services;

public sealed record AudioLocalizationAsset(string Id, string Path)
{
    public string DisplayName => Path;
}

public sealed record AudioLocalizationCell(string Culture, string? AssetId, bool IsEditable,
    IReadOnlyList<AudioLocalizationAsset> Assets);

public sealed record AudioLocalizationRow(string AssetId, string Path, IReadOnlyList<AudioLocalizationCell> Cells);
public sealed record AudioLocalizationScanItem(string LogicalPath, string Status, string Details);
public sealed record AudioLocalizationScanSuggestion(string LogicalPath, string BaseAssetId,
    string BaseCulture, IReadOnlyDictionary<string, string> Variants);
public sealed record AudioLocalizationScanPreview(IReadOnlyList<AudioLocalizationScanSuggestion> Suggestions,
    IReadOnlyList<AudioLocalizationScanItem> Items)
{
    public bool HasChanges => Suggestions.Any(suggestion => suggestion.Variants.Count > 0);
}
public sealed record AudioLocalizationSnapshot(IReadOnlyList<string> Languages,
    IReadOnlyList<AudioLocalizationRow> Rows, IReadOnlyList<AudioLocalizationAsset> Assets);

/// <summary>Edits the project audio catalog through the normal localization file/history path.</summary>
public sealed class AudioLocalizationAuthoringService(IProjectContentSession content, LocalizationDocumentStore store,
    LocalizationAuthoringService authoring, IAssetManager assets, IProjectService projects)
{
    private const string CatalogPath = LocalizationJson.AudioCatalogPath;
    private readonly SemaphoreSlim _writes = new(1, 1);
    public IProjectContentSession Content => content;

    public async Task<AudioLocalizationSnapshot> ReadAsync(CancellationToken cancellationToken = default)
    {
        Active();
        var configuration = projects.Current!.Configuration.ReadDefaultOptions();
        var cultures = new List<string> { configuration.TargetLocale.Code };
        cultures.AddRange(configuration.AvailableLocales.Select(locale => locale.Code));
        var file = store.CaptureFile(CatalogPath);
        var catalog = AudioAssetLocalizationCatalog.Parse(LocalizationJson.Decode(file.Data));
        cultures.AddRange(catalog.Entries.Select(entry => entry.BaseCulture));
        cultures.AddRange(catalog.Entries.SelectMany(entry => entry.Variants.Keys));
        var languages = cultures.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var gameFiles = await assets.GetFilesAsync("audio", cancellationToken);
        var options = gameFiles.Select(file => new AudioLocalizationAsset(file.Id, file.Path.Replace('\\', '/')))
            .OrderBy(asset => asset.Path, StringComparer.OrdinalIgnoreCase).ToArray();
        var selectableAssets = new[] { new AudioLocalizationAsset("", "—") }.Concat(options).ToArray();
        var optionById = options.ToDictionary(option => option.Id, StringComparer.OrdinalIgnoreCase);
        var rows = catalog.Entries.Select(entry => new AudioLocalizationRow(entry.AssetId,
            optionById.GetValueOrDefault(entry.AssetId)?.Path ?? entry.AssetId,
            languages.Select(culture =>
            {
                var assetId = culture.Equals(entry.BaseCulture, StringComparison.OrdinalIgnoreCase)
                    ? entry.AssetId : entry.Variants.GetValueOrDefault(culture);
                var cellAssets = assetId is not null && !optionById.ContainsKey(assetId)
                    ? selectableAssets.Append(new AudioLocalizationAsset(assetId, $"[missing] {assetId}")).ToArray()
                    : selectableAssets;
                return new AudioLocalizationCell(culture, assetId,
                    !culture.Equals(entry.BaseCulture, StringComparison.OrdinalIgnoreCase), cellAssets);
            }).ToArray()))
            .OrderBy(row => row.Path, StringComparer.OrdinalIgnoreCase).ToArray();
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
            if (!cell.IsEditable) throw new InvalidOperationException("The base audio resource cannot be replaced in its own culture column.");
            if (assetId is not null && !snapshot.Assets.Any(asset => asset.Id.Equals(assetId, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException($"Audio resource '{assetId}' is not available in the project.");
            await content.CommitDraftsAsync();
            var file = store.CaptureFile(CatalogPath);
            var catalog = AudioAssetLocalizationCatalog.Parse(LocalizationJson.Decode(file.Data));
            var entries = catalog.Entries.ToDictionary(entry => entry.AssetId, StringComparer.OrdinalIgnoreCase);
            if (!entries.TryGetValue(baseAssetId, out var current)) throw new InvalidOperationException("The audio localization row no longer exists.");
            var variants = new Dictionary<string, string>(current.Variants, StringComparer.OrdinalIgnoreCase);
            if (assetId is null) variants.Remove(culture);
            else variants[culture] = assetId;
            entries[baseAssetId] = new(current.AssetId, current.BaseCulture, variants);
            var after = new AudioAssetLocalizationCatalog(entries.Values).ToJson();
            await authoring.ApplyAsync(store.Prepare(new LocalizationFilePatch(file, Encoding.UTF8.GetBytes(after))),
                $"{row.Path} · {culture}", "History.GameText");
        }
        finally { _writes.Release(); }
    }

    public async Task<AudioLocalizationScanPreview> ScanAsync(CancellationToken cancellationToken = default)
    {
        Active();
        var baseCulture = projects.Current!.Configuration.ReadDefaultOptions().TargetLocale.Code;
        var snapshot = await ReadAsync(cancellationToken);
        var fileGroups = new Dictionary<string, Dictionary<string, List<AudioLocalizationAsset>>>(StringComparer.OrdinalIgnoreCase);
        foreach (var asset in snapshot.Assets)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var tagged = AudioLocalizationFileNameScanner.Identify(asset.Path);
            var culture = tagged.Culture ?? baseCulture;
            if (!fileGroups.TryGetValue(tagged.LogicalPath, out var byCulture)) fileGroups.Add(tagged.LogicalPath, byCulture = new(StringComparer.OrdinalIgnoreCase));
            if (!byCulture.TryGetValue(culture, out var candidates)) byCulture.Add(culture, candidates = []);
            candidates.Add(asset);
        }

        var catalog = AudioAssetLocalizationCatalog.Parse(LocalizationJson.Decode(store.CaptureFile(CatalogPath).Data));
        var entries = catalog.Entries.ToDictionary(entry => entry.AssetId, StringComparer.OrdinalIgnoreCase);
        var suggestions = new List<AudioLocalizationScanSuggestion>();
        var items = new List<AudioLocalizationScanItem>();
        foreach (var (logicalPath, byCulture) in fileGroups.OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase))
        {
            var baseCandidates = byCulture.GetValueOrDefault(baseCulture) ?? [];
            if (baseCandidates.Count != 1)
            {
                items.Add(new(logicalPath, baseCandidates.Count == 0 ? "missing-base" : "ambiguous-base",
                    baseCandidates.Count == 0 ? $"No '{baseCulture}' base audio was found." : $"Multiple '{baseCulture}' base audio files match this name."));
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

    public async Task ApplyScanAsync(AudioLocalizationScanPreview preview, CancellationToken cancellationToken = default)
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
            var catalog = AudioAssetLocalizationCatalog.Parse(LocalizationJson.Decode(file.Data));
            var available = (await assets.GetFilesAsync("audio", cancellationToken)).ToDictionary(item => item.Id, StringComparer.OrdinalIgnoreCase);
            var entries = catalog.Entries.ToDictionary(entry => entry.AssetId, StringComparer.OrdinalIgnoreCase);
            foreach (var suggestion in preview.Suggestions)
            {
                if (!available.ContainsKey(suggestion.BaseAssetId)) continue;
                if (!entries.TryGetValue(suggestion.BaseAssetId, out var entry))
                    entry = new(suggestion.BaseAssetId, suggestion.BaseCulture, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));
                var variants = new Dictionary<string, string>(entry.Variants, StringComparer.OrdinalIgnoreCase);
                foreach (var (culture, id) in suggestion.Variants)
                {
                    if (culture.Equals(entry.BaseCulture, StringComparison.OrdinalIgnoreCase) || variants.ContainsKey(culture)) continue;
                    if (available.ContainsKey(id)) variants.Add(culture, id);
                }
                entries[suggestion.BaseAssetId] = entry with { Variants = variants };
            }
            var after = new AudioAssetLocalizationCatalog(entries.Values).ToJson();
            if (after == LocalizationJson.Decode(file.Data)) return;
            await authoring.ApplyAsync(store.Prepare(new LocalizationFilePatch(file, Encoding.UTF8.GetBytes(after))),
                "Audio resource scan", "History.GameText");
        }
        finally { _writes.Release(); }
    }

    private void Active()
    {
        if (projects.Current is null || content.RepairRequired) throw new InvalidOperationException("Audio localization is unavailable without an editable project.");
    }
}

public sealed record AudioLocalizationFileIdentity(string LogicalPath, string? Culture);

public static class AudioLocalizationFileNameScanner
{
    public static AudioLocalizationFileIdentity Identify(string path)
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
