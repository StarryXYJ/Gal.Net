using System.IO;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GalNet.Editor.Abstraction.Services;
using GalNet.Editor.Services.Interfaces;
using GalNet.Editor.Shared.Services;

namespace GalNet.Editor.ViewModels;

public sealed partial class ExportPanelViewModel : ObservableObject
{
    private readonly IProjectService _projects;
    private readonly IFileDialogService _dialogs;
    private readonly IGameExportService _exporter;

    public IEditorLocalizationService L { get; }
    public IReadOnlyList<ExportModeOption> Modes { get; }

    [ObservableProperty] private string _outputDirectory = "";
    [ObservableProperty] private bool _isExporting;
    [ObservableProperty] private ExportModeOption _selectedMode;
    [ObservableProperty] private string _applicationDirectory = "";
    [ObservableProperty] private string _runtimeIdentifier = "win-x64";
    [ObservableProperty] private string _applicationEntryPoint = "GalNet.Sample.CrossPlatform.Desktop.exe";
    [ObservableProperty] private string _applicationVersion = "1.0.0";
    [ObservableProperty] private string _mediaDirectory = "";
    [ObservableProperty] private string _miniaudioNativePath = "";
    [ObservableProperty] private string _sampleFlavor = "Player";
    [ObservableProperty] private string _compilation = "IL";

    public IReadOnlyList<string> RuntimeIdentifiers { get; } = ["win-x64", "linux-x64"];
    public IReadOnlyList<string> SampleFlavors { get; } = ["Player", "Developer"];
    public IReadOnlyList<string> Compilations { get; } = ["IL", "R2R", "AOT"];

    public string PackageName => $"{_projects.Current?.Name ?? "game"}.galpak";
    public string PackagePath => Path.Combine(OutputDirectory, IsApplicationMode
        ? $"{_projects.Current?.Id ?? "game"}{(RuntimeIdentifier == "linux-x64" ? ".tar.gz" : ".zip")}" : IsPackageMode ? PackageName : "pak");
    public bool IsPackageMode => SelectedMode.Key == "package";
    public bool IsApplicationMode => SelectedMode.Key == "application";
    public bool IsDirectoryMode => SelectedMode.Key == "directory";
    public bool IsLinux => RuntimeIdentifier == "linux-x64";

    public ExportPanelViewModel(IProjectService projects, IFileDialogService dialogs, IGameExportService exporter, IEditorLocalizationService localization)
    {
        _projects = projects;
        _dialogs = dialogs;
        _exporter = exporter;
        L = localization;
        OutputDirectory = projects.Current?.OutputPath ?? "";
        Modes =
        [
            new("package", L["Export.Mode.Galpak"]),
            new("directory", L["Export.Mode.Directory"]),
            new("application", L["Export.Mode.Application"])
        ];
        _selectedMode = Modes[0];
    }

    [RelayCommand]
    private async Task BrowseApplicationAsync()
    {
        var path = await _dialogs.OpenFolderPickerAsync(L["Export.ApplicationDirectory"]);
        if (!string.IsNullOrWhiteSpace(path)) ApplicationDirectory = path;
    }

    [RelayCommand]
    private async Task BrowseAsync()
    {
        var path = await _dialogs.OpenFolderPickerAsync(L["Export.SelectDirectory"]);
        if (!string.IsNullOrWhiteSpace(path)) OutputDirectory = path;
    }

    public async Task<GameExportResult> ExportAsync(CancellationToken cancellationToken)
    {
        if (IsExporting || string.IsNullOrWhiteSpace(OutputDirectory) || _projects.Current is null
            || !Modes.Contains(SelectedMode))
            return GameExportResult.Failed(L["Export.Unavailable"]);

        IsExporting = true;
        try
        {
            if (IsApplicationMode)
            {
                if (string.IsNullOrWhiteSpace(ApplicationDirectory) || string.IsNullOrWhiteSpace(ApplicationEntryPoint) || string.IsNullOrWhiteSpace(ApplicationVersion))
                    return GameExportResult.Failed(L["Export.ApplicationRequired"]);
                var request = new BuildComposeRequest(ApplicationDirectory, _projects.Current.RootPath, PackagePath, RuntimeIdentifier,
                    ApplicationEntryPoint, ApplicationVersion, SampleFlavor: SampleFlavor, PublishProfile: "Desktop", Compilation: Compilation,
                    MiniaudioNativePath: string.IsNullOrWhiteSpace(MiniaudioNativePath) ? null : MiniaudioNativePath,
                    MediaDirectory: RuntimeIdentifier == "linux-x64" ? MediaDirectory : null);
                return await _exporter.ExportApplicationAsync(request, cancellationToken);
            }
            return IsPackageMode
                ? await _exporter.ExportAsync(OutputDirectory, cancellationToken)
                : await _exporter.ExportDirectoryAsync(PackagePath, cancellationToken);
        }
        catch (Exception error) { return GameExportResult.Failed(error.Message); }
        finally { IsExporting = false; }
    }

    partial void OnOutputDirectoryChanged(string value) => OnPropertyChanged(nameof(PackagePath));
    partial void OnRuntimeIdentifierChanged(string value)
    {
        if (ApplicationEntryPoint is "GalNet.Sample.CrossPlatform.Desktop.exe" or "GalNet.Sample.CrossPlatform.Desktop")
            ApplicationEntryPoint = value == "linux-x64" ? "GalNet.Sample.CrossPlatform.Desktop" : "GalNet.Sample.CrossPlatform.Desktop.exe";
        OnPropertyChanged(nameof(PackagePath));
        OnPropertyChanged(nameof(IsLinux));
    }
    partial void OnSelectedModeChanged(ExportModeOption value)
    {
        OnPropertyChanged(nameof(IsPackageMode));
        OnPropertyChanged(nameof(IsApplicationMode));
        OnPropertyChanged(nameof(IsDirectoryMode));
        OnPropertyChanged(nameof(PackagePath));
    }
}

public sealed record ExportModeOption(string Key, string Label)
{
    public override string ToString() => Label;
}
