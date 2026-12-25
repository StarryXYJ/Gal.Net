using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GalNet.Core.I18n;
using GalNet.Editor.Abstraction.Services;
using GalNet.Editor.Commands;
using GalNet.Editor.Services;
using GalNet.Editor.Themes;
using GalNet.Editor.Shared.Services;
using Serilog;

namespace GalNet.Editor.ViewModels;

public partial class EditorSettingsPanelViewModel : ObservableObject, IDisposable
{
    private readonly IEditorSettingsService _editorSettings;
    private readonly IThemeRegistry _themeRegistry;
    private readonly IThemeService _themeService;
    private readonly EditorShortcutService _shortcutService;
    private readonly IFileDialogService _dialogs;
    private readonly EditorVlcManager _vlc = new();
    private bool _loading;
    private string _autoContracts = "";
    [ObservableProperty] private string _defaultApplicationPath = "";
    [ObservableProperty] private string _defaultContractsDirectory = "";
    private readonly PropertyChangedEventHandler _localizationChanged;

    private EditorText? _statusMessage;
    private void SetStatus(EditorText text) { _statusMessage = text; StatusText = text.Render(L); }
    public IEditorLocalizationService L { get; }

    [ObservableProperty]
    private ThemeSelectionItem? _selectedTheme;

    [ObservableProperty]
    private CultureInfo? _selectedCulture;

    [ObservableProperty]
    private string _statusText = "";

    [ObservableProperty]
    private bool _autoSaveProject = true;

    [ObservableProperty]
    private bool _expandNewEntries;

    [ObservableProperty]
    private double _fontSize = EditorTypography.DefaultSize;

    [ObservableProperty] private bool _vlcSupported;
    [ObservableProperty] private bool _vlcAvailable;
    [ObservableProperty] private bool _vlcEnabled;
    [ObservableProperty] private bool _vlcBusy;
    [ObservableProperty] private string _vlcStatus = "";

    public ObservableCollection<ThemeSelectionItem> AvailableThemes { get; } = [];
    public ObservableCollection<CultureInfo> AvailableCultures { get; } = [];
    public ObservableCollection<ShortcutSettingItemViewModel> Shortcuts { get; } = [];

    [ObservableProperty]
    private string _shortcutSearchText = "";

    public EditorSettingsPanelViewModel(
        IEditorSettingsService editorSettings,
        IThemeRegistry themeRegistry,
        IThemeService themeService,
        EditorShortcutService shortcutService,
        IEditorLocalizationService localization, IFileDialogService dialogs)
    {
        _editorSettings = editorSettings;
        _dialogs = dialogs;
        _themeRegistry = themeRegistry;
        _themeService = themeService;
        _shortcutService = shortcutService;
        L = localization;

        _localizationChanged = (_, e) =>
        {
            if (e.PropertyName == "Item[]")
            {
                ReloadDisplayNames();
                if (_statusMessage is not null) StatusText = _statusMessage.Render(L);
            }
        };
        L.PropertyChanged += _localizationChanged;


        LoadFromSettings();
        ReloadShortcuts();
    }

    public void Dispose()
    {
        L.PropertyChanged -= _localizationChanged;
        Shortcuts.Clear();
        GC.SuppressFinalize(this);
    }

    private void LoadFromSettings()
    {
        _loading = true;
        ReloadDisplayNames();

        var settings = _editorSettings.GetSettings();
        SelectedTheme = AvailableThemes.FirstOrDefault(theme =>
                            string.Equals(theme.Name, settings.Theme, StringComparison.OrdinalIgnoreCase))
                        ?? AvailableThemes.FirstOrDefault(theme => theme.Name == "Violet")
                        ?? AvailableThemes.FirstOrDefault();

        SelectedCulture = AvailableCultures.FirstOrDefault(culture =>
                              string.Equals(culture.Name, settings.UiLocale.Code, StringComparison.OrdinalIgnoreCase))
                          ?? AvailableCultures.FirstOrDefault(culture => culture.Name == "zh-CN")
                          ?? AvailableCultures.FirstOrDefault();
        AutoSaveProject = settings.AutoSaveProject;
        ExpandNewEntries = settings.ExpandNewEntries;
        FontSize = EditorTypography.Normalize(settings.FontSize);
        DefaultContractsDirectory = settings.DefaultContractsDirectory ?? "";
        DefaultApplicationPath = settings.DefaultApplicationPath ?? "";
        VlcSupported = _vlc.Supported;
        VlcAvailable = _vlc.Available;
        VlcEnabled = _vlc.Enabled;
        VlcStatus = L[VlcAvailable ? "Settings.Vlc.Downloaded" : "Settings.Vlc.NotDownloaded"];
        _loading = false;
        try { if (!string.IsNullOrWhiteSpace(DefaultApplicationPath) && ProjectContractSource.FindForApplication(DefaultApplicationPath) == DefaultContractsDirectory) _autoContracts = DefaultContractsDirectory; } catch (Exception) { }
    }

    partial void OnVlcEnabledChanged(bool value)
    {
        if (_loading) return;
        try
        {
            _vlc.SetEnabled(value);
            VlcStatus = L["Settings.Vlc.Restart"];
        }
        catch (Exception error) when (error is System.IO.IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            _loading = true; VlcEnabled = _vlc.Enabled; _loading = false;
            VlcStatus = L.Format("Settings.Vlc.Error", error.Message);
        }
    }

    [RelayCommand]
    private async System.Threading.Tasks.Task DownloadVlcAsync()
    {
        VlcBusy = true;
        VlcStatus = L["Settings.Vlc.Downloading"];
        try
        {
            await _vlc.DownloadAsync();
            VlcAvailable = _vlc.Available;
            VlcStatus = L["Settings.Vlc.Downloaded"];
        }
        catch (Exception error) when (error is System.IO.IOException or UnauthorizedAccessException or InvalidOperationException
            or System.Net.Http.HttpRequestException or System.Threading.Tasks.TaskCanceledException)
        { VlcStatus = L.Format("Settings.Vlc.Error", error.Message); }
        finally { VlcBusy = false; }
    }

    private void ReloadDisplayNames()
    {
        var wasLoading = _loading;
        _loading = true;
        try
        {
            var selectedThemeName = SelectedTheme?.Name;
            AvailableThemes.Clear();
            foreach (var theme in _themeRegistry.GetAvailableThemes().Values)
                AvailableThemes.Add(new ThemeSelectionItem(theme.Name, L[theme.DisplayKey]));
            if (AvailableCultures.Count == 0)
                foreach (var culture in L.AvailableCultures) AvailableCultures.Add(culture);
            SelectedTheme = AvailableThemes.FirstOrDefault(theme => theme.Name == selectedThemeName) ?? SelectedTheme;
            ReloadShortcuts(preserveDrafts: true);
        }
        finally { _loading = wasLoading; }
    }

    partial void OnDefaultApplicationPathChanged(string value)
    {
        if (_loading) return;
        var settings = _editorSettings.GetSettings();
        settings.DefaultApplicationPath = value;
        if (string.IsNullOrWhiteSpace(DefaultContractsDirectory) || DefaultContractsDirectory == _autoContracts)
        {
            _autoContracts = "";
            try { if (!string.IsNullOrWhiteSpace(value)) _autoContracts = ProjectContractSource.FindForApplication(value); }
            catch (Exception) { }
            DefaultContractsDirectory = _autoContracts;
        }
        _editorSettings.SaveSettings();
    }

    partial void OnDefaultContractsDirectoryChanged(string value)
    {
        if (_loading) return;
        _editorSettings.GetSettings().DefaultContractsDirectory = value;
        _editorSettings.SaveSettings();
    }

    [RelayCommand] private async System.Threading.Tasks.Task BrowseDefaultApplicationAsync()
    {
        var paths = await _dialogs.OpenFilePickerAsync(L["NewProject.BrowseApplication"], false);
        if (paths.Count > 0) DefaultApplicationPath = paths[0];
    }
    [RelayCommand] private async System.Threading.Tasks.Task BrowseDefaultContractsAsync()
    {
        var path = await _dialogs.OpenFolderPickerAsync(L["NewProject.BrowseContracts"]);
        if (path is not null) DefaultContractsDirectory = path;
    }

    partial void OnShortcutSearchTextChanged(string value) => ReloadShortcuts();

    private void ReloadShortcuts(bool preserveDrafts = false)
    {
        var drafts = preserveDrafts ? Shortcuts.ToDictionary(item => item.CommandId, item => item.GestureText) : null;
        var search = ShortcutSearchText.Trim();
        Shortcuts.Clear();
        foreach (var command in _shortcutService.Commands.Where(command =>
                     string.IsNullOrEmpty(search) ||
                     command.Id.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                     L[command.DisplayNameKey.Key].Contains(search, StringComparison.CurrentCultureIgnoreCase) ||
                     L[command.CategoryKey.Key].Contains(search, StringComparison.CurrentCultureIgnoreCase)))
        {
            var item = new ShortcutSettingItemViewModel(command, _shortcutService, L);
            if (drafts?.TryGetValue(command.Id, out var draft) == true) item.GestureText = draft;
            Shortcuts.Add(item);
        }
    }

    [RelayCommand]
    private void ResetAllShortcuts()
    {
        try
        {
            _shortcutService.ResetAll();
            ReloadShortcuts();
            SetStatus(new("Settings.Saved"));
        }
        catch (Exception error) { Log.Error(error, "Failed to reset shortcuts"); SetStatus(new("Settings.SaveFailed")); }
    }

    partial void OnSelectedThemeChanged(ThemeSelectionItem? value)
    {
        if (_loading || value is null) return;

        var settings = _editorSettings.GetSettings();
        settings.Theme = value.Name;
        _themeService.ApplyThemeByName(value.Name);
        _editorSettings.SaveSettings();

        SetStatus(new("Settings.ThemeChanged", value.Name));
    }

    partial void OnSelectedCultureChanged(CultureInfo? value)
    {
        if (_loading || value is null) return;
        if (L.CurrentCulture.Name == value.Name) return;

        var settings = _editorSettings.GetSettings();
        settings.UiLocale = new I18nLocale(value.Name);
        _editorSettings.SaveSettings();
        L.ApplyCulture(value);

        SetStatus(new("Settings.Saved"));
    }

    partial void OnFontSizeChanged(double value)
    {
        if (_loading) return;
        var size = EditorTypography.Normalize(value);
        if (size != value) { FontSize = size; return; }
        _editorSettings.GetSettings().FontSize = size;
        if (Application.Current is { } app) EditorTypography.Apply(app.Resources, size);
        _editorSettings.SaveSettings();
        SetStatus(new("Settings.Saved"));
    }

    partial void OnExpandNewEntriesChanged(bool value)
    {
        if (_loading) return;
        _editorSettings.GetSettings().ExpandNewEntries = value;
        _editorSettings.SaveSettings();
        SetStatus(new("Settings.Saved"));
    }

    partial void OnAutoSaveProjectChanged(bool value)
    {
        if (_loading) return;
        var settings = _editorSettings.GetSettings();
        settings.AutoSaveProject = value;
        _editorSettings.SaveSettings();
        SetStatus(new(value ? "Settings.AutoSaveEnabled" : "Settings.AutoSaveDisabled"));
    }

    [RelayCommand]
    private void SaveSettings()
    {
        try
        {
            var settings = _editorSettings.GetSettings();
            if (SelectedTheme is not null)
                settings.Theme = SelectedTheme.Name;
            if (SelectedCulture is not null)
                settings.UiLocale = new I18nLocale(SelectedCulture.Name);

            _editorSettings.SaveSettings();

            SetStatus(new("Settings.Saved"));
            Log.Information("Editor settings saved: Theme={Theme}, Locale={Locale}", settings.Theme, settings.UiLocale);
        }
        catch (Exception ex)
        {
            SetStatus(new("Settings.SaveFailed"));
            Log.Error(ex, "Failed to save editor settings");
        }
    }
}

public sealed record ThemeSelectionItem(string Name, string DisplayName);

public sealed partial class ShortcutSettingItemViewModel : ObservableObject
{
    private readonly IEditorShortcutCommandDefinition _definition;
    private readonly EditorShortcutService _service;
    private readonly IEditorLocalizationService _localization;

    public string CommandId => _definition.Id;
    public string DisplayName { get; }
    public string Category { get; }
    public string Context => _definition.Context;
    public string DefaultGestureText => _definition.DefaultGesture?.ToString() ?? "";

    [ObservableProperty]
    private string _gestureText;

    [ObservableProperty]
    private string _validationMessage = "";

    public ShortcutSettingItemViewModel(
        IEditorShortcutCommandDefinition definition,
        EditorShortcutService service,
        IEditorLocalizationService localization)
    {
        _definition = definition;
        _localization = localization;
        _service = service;
        DisplayName = localization[definition.DisplayNameKey.Key];
        Category = localization[definition.CategoryKey.Key];
        _gestureText = definition.Gesture?.ToString() ?? "";
    }

    partial void OnGestureTextChanged(string value)
    {
        ValidationMessage = Validate(value);
    }

    public void ApplyGesture(string value)
    {
        var issue = Validate(value);
        if (!string.IsNullOrEmpty(issue)) { ValidationMessage = issue; return; }
        try
        {
            _service.SetGesture(CommandId, string.IsNullOrWhiteSpace(value) ? null : KeyGesture.Parse(value));
            GestureText = _definition.Gesture?.ToString() ?? "";
            ValidationMessage = "";
        }
        catch (Exception) { ValidationMessage = _localization["Settings.SaveFailed"]; }
    }

    [RelayCommand]
    private void Reset()
    {
        try
        {
            _service.ResetGesture(CommandId);
            GestureText = _definition.Gesture?.ToString() ?? "";
            ValidationMessage = "";
        }
        catch (Exception error) { ValidationMessage = error is InvalidOperationException ? error.Message : _localization["Settings.SaveFailed"]; }
    }

    private string Validate(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";
        try
        {
            var gesture = KeyGesture.Parse(value);
            var conflict = _service.FindConflict(CommandId, Context, gesture);
            return conflict is null ? "" : _localization.Format("Settings.ShortcutConflict", conflict.Id);
        }
        catch
        {
            return _localization["Settings.ShortcutInvalid"];
        }
    }
}
