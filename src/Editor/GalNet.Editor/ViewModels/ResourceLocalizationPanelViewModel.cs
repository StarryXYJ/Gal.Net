using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GalNet.Editor.Abstraction.Changes;
using GalNet.Editor.History;
using GalNet.Editor.Services;

namespace GalNet.Editor.ViewModels;

public sealed partial class ResourceLocalizationCellViewModel : ObservableObject
{
    private readonly Action<ResourceLocalizationCellViewModel, string?> _changed;
    private string? _assetId;
    private bool _refreshing;

    public string Culture { get; }
    public bool IsEditable { get; }
    public IReadOnlyList<ResourceLocalizationAsset> Assets { get; }
    public string? AssetId
    {
        get => _assetId;
        set
        {
            if (!SetProperty(ref _assetId, value) || _refreshing) return;
            _changed(this, value);
        }
    }

    public ResourceLocalizationCellViewModel(ResourceLocalizationCell cell, Action<ResourceLocalizationCellViewModel, string?> changed)
    {
        Culture = cell.Culture;
        IsEditable = cell.IsEditable;
        Assets = cell.Assets;
        _changed = changed;
        Refresh(cell);
    }

    public void Refresh(ResourceLocalizationCell cell)
    {
        _refreshing = true;
        AssetId = cell.AssetId;
        _refreshing = false;
    }
}

public sealed class ResourceLocalizationRowViewModel : ObservableObject
{
    private readonly Action<ResourceLocalizationCellViewModel, string?> _changed;
    private IReadOnlyList<ResourceLocalizationCellViewModel> _cells = [];
    public string AssetId { get; private set; }
    public string Path { get; private set; }
    public string TypeId { get; private set; }
    public IReadOnlyList<ResourceLocalizationCellViewModel> Cells => _cells;

    public ResourceLocalizationRowViewModel(ResourceLocalizationRow row, Action<ResourceLocalizationCellViewModel, string?> changed)
    {
        AssetId = row.AssetId;
        Path = row.Path;
        TypeId = row.TypeId;
        _changed = changed;
        Update(row);
    }

    public void Update(ResourceLocalizationRow row)
    {
        var oldCells = _cells.ToDictionary(cell => cell.Culture, StringComparer.OrdinalIgnoreCase);
        _cells = row.Cells.Select(cell =>
        {
            if (!oldCells.TryGetValue(cell.Culture, out var existing)) return new ResourceLocalizationCellViewModel(cell, _changed);
            existing.Refresh(cell);
            return existing;
        }).ToArray();
        if (Path != row.Path) { Path = row.Path; OnPropertyChanged(nameof(Path)); }
        if (TypeId != row.TypeId) { TypeId = row.TypeId; OnPropertyChanged(nameof(TypeId)); }
        if (AssetId != row.AssetId) { AssetId = row.AssetId; OnPropertyChanged(nameof(AssetId)); }
        OnPropertyChanged(nameof(Cells));
    }
}

public sealed class ResourceLocalizationPreviewItemViewModel(ResourceLocalizationScanItem item)
{
    public string LogicalPath { get; } = item.LogicalPath;
    public string Status { get; } = item.Status;
    public string Details { get; } = item.Details;
}

public sealed partial class ResourceLocalizationPanelViewModel : ObservableObject, IUndoRedoTarget, IDisposable
{
    private readonly ResourceLocalizationAuthoringService _service;
    private readonly IDisposable _contentSubscription;
    private bool _disposed;
    private IReadOnlyList<ResourceLocalizationRowViewModel> _allRows = [];
    private ResourceLocalizationScanPreview? _scan;

    public IUndoRedoHistory UndoRedoHistory { get; }
    public ObservableCollection<string> Languages { get; } = [];
    public ObservableCollection<ResourceLocalizationRowViewModel> Rows { get; } = [];
    public ObservableCollection<ResourceLocalizationPreviewItemViewModel> ScanItems { get; } = [];
    [ObservableProperty] private string _search = "";
    [ObservableProperty] private string _message = "";
    [ObservableProperty] private bool _busy;
    [ObservableProperty] private bool _hasScan;

    public ResourceLocalizationPanelViewModel(ResourceLocalizationAuthoringService service, EditorHistories histories)
    {
        _service = service;
        UndoRedoHistory = histories.Content;
        service.Content.Changed += OnContentChanged;
        service.Content.ExternalReloaded += OnExternalReloaded;
        RefreshCommand.Execute(null);
        _contentSubscription = new DelegateDisposable(() =>
        {
            service.Content.Changed -= OnContentChanged;
            service.Content.ExternalReloaded -= OnExternalReloaded;
        });
    }

    partial void OnSearchChanged(string value) => ProjectRows();
    public bool CanApplyScan => _scan?.HasChanges == true && !Busy;
    partial void OnBusyChanged(bool value) => OnPropertyChanged(nameof(CanApplyScan));

    [RelayCommand]
    public async Task RefreshAsync()
    {
        if (_disposed || Busy) return;
        Busy = true;
        try
        {
            var snapshot = await _service.ReadAsync();
            var old = _allRows.ToDictionary(row => row.AssetId, StringComparer.OrdinalIgnoreCase);
            Languages.Clear();
            foreach (var language in snapshot.Languages) Languages.Add(language);
            _allRows = snapshot.Rows.Select(row =>
            {
                if (!old.TryGetValue(row.AssetId, out var existing)) return new ResourceLocalizationRowViewModel(row, SaveCellAsync);
                existing.Update(row);
                return existing;
            }).ToArray();
            ProjectRows();
            Message = "";
        }
        catch (Exception error) { Message = error.Message; }
        finally { Busy = false; }
    }

    [RelayCommand]
    private async Task ScanAsync()
    {
        if (_disposed || Busy) return;
        Busy = true;
        try
        {
            _scan = await _service.ScanAsync();
            ScanItems.Clear();
            foreach (var item in _scan.Items) ScanItems.Add(new(item));
            foreach (var suggestion in _scan.Suggestions)
                ScanItems.Add(new(new ResourceLocalizationScanItem(suggestion.LogicalPath, "candidate",
                    $"{suggestion.Variants.Count} empty language cell(s) can be filled.")));
            HasScan = true;
            Message = _scan.Suggestions.Count == 0 ? "No mappings can be added from the current files." : "";
        }
        catch (Exception error) { Message = error.Message; }
        finally { Busy = false; OnPropertyChanged(nameof(CanApplyScan)); }
    }

    [RelayCommand]
    private async Task ApplyScanAsync()
    {
        if (_disposed || Busy || _scan is null) return;
        Busy = true;
        try
        {
            await _service.ApplyScanAsync(_scan);
            _scan = null;
            HasScan = false;
            ScanItems.Clear();
            Busy = false;
            await RefreshAsync();
        }
        catch (Exception error) { Message = error.Message; }
        finally { Busy = false; OnPropertyChanged(nameof(CanApplyScan)); }
    }

    [RelayCommand]
    private void CancelScan()
    {
        _scan = null;
        HasScan = false;
        ScanItems.Clear();
        OnPropertyChanged(nameof(CanApplyScan));
    }

    private async void SaveCellAsync(ResourceLocalizationCellViewModel cell, string? assetId)
    {
        if (_disposed) return;
        Busy = true;
        try
        {
            var row = _allRows.Single(item => item.Cells.Contains(cell));
            await _service.SetCellAsync(row.AssetId, cell.Culture, assetId?.Length == 0 ? null : assetId);
            Message = "";
        }
        catch (Exception error)
        {
            Message = error.Message;
            Busy = false;
            await RefreshAsync();
        }
        finally { Busy = false; OnPropertyChanged(nameof(CanApplyScan)); }
    }

    private void OnContentChanged()
    {
        if (!_disposed) RefreshCommand.Execute(null);
    }

    private void OnExternalReloaded() => CancelScanCommand.Execute(null);

    private void ProjectRows()
    {
        var visible = _allRows.Where(row => string.IsNullOrWhiteSpace(Search)
            || row.Path.Contains(Search, StringComparison.OrdinalIgnoreCase)
            || row.AssetId.Contains(Search, StringComparison.OrdinalIgnoreCase)
            || row.TypeId.Contains(Search, StringComparison.OrdinalIgnoreCase)
            || row.Cells.Any(cell => cell.Culture.Contains(Search, StringComparison.OrdinalIgnoreCase)
                || cell.AssetId?.Contains(Search, StringComparison.OrdinalIgnoreCase) == true)).ToArray();
        Rows.Clear();
        foreach (var row in visible) Rows.Add(row);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _contentSubscription.Dispose();
    }

    private sealed class DelegateDisposable(Action dispose) : IDisposable
    {
        private Action? _dispose = dispose;
        public void Dispose() => Interlocked.Exchange(ref _dispose, null)?.Invoke();
    }
}
