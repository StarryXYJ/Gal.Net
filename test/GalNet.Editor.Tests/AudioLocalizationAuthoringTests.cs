using GalNet.Contracts.Builtins;
using GalNet.Core.I18n;
using GalNet.Editor.Abstraction.Services;
using GalNet.Editor.History;
using GalNet.Editor.Services;
using GalNet.Editor.Services.Interfaces;
using GalNet.Editor.Shared.Services;
using Microsoft.Extensions.DependencyInjection;

namespace GeneralTest.Editor;

public sealed partial class ProjectWorkspaceLifecycleTests
{
    [Test]
    public async Task AudioLocalizationCellEditParticipatesInProjectUndoAndRedo()
    {
        using var services = Services();
        var projects = services.GetRequiredService<IProjectService>();
        var project = await projects.CreateAsync(Path.Combine(_root, "AudioLocalizationUndo"), "Audio localization",
            new DefaultProjectOptions
            {
                TargetLocale = new("en-US"),
                AvailableLocales = [new("en-US"), new("zh-CN")]
            }.ToConfiguration(), Contracts());
        try
        {
            var files = project.Services.GetRequiredService<ProjectFileAuthoringService>();
            await files.ExecuteAsync(new(ProjectFileAction.CreateFile, [], "Assets/voice.ogg", Content: [1]));
            await files.ExecuteAsync(new(ProjectFileAction.CreateFile, [], "Assets/voice.zh-CN.ogg", Content: [2]));
            await files.ExecuteAsync(new(ProjectFileAction.CreateFile, [], "Assets/manual.ogg", Content: [3]));
            var assets = project.Services.GetRequiredService<IAssetCatalogService>();
            var baseId = assets.GetEntry("voice.ogg")!.Id!;
            var scannedId = assets.GetEntry("voice.zh-CN.ogg")!.Id!;
            var manualId = assets.GetEntry("manual.ogg")!.Id!;
            var authoring = project.Services.GetRequiredService<AudioLocalizationAuthoringService>();
            var history = project.Services.GetRequiredService<EditorHistories>().Content;
            await authoring.ApplyScanAsync(await authoring.ScanAsync());
            history.Clear();

            await authoring.SetCellAsync(baseId, "zh-CN", manualId);
            Assert.That(AudioAssetLocalizationCatalog.Parse(LocalizationJson.Decode(
                project.Services.GetRequiredService<LocalizationDocumentStore>().CaptureFile(LocalizationJson.AudioCatalogPath).Data))
                .ResolveAssetId(baseId, "zh-CN", "en-US"), Is.EqualTo(manualId));

            await history.UndoAsync();
            Assert.That(AudioAssetLocalizationCatalog.Parse(LocalizationJson.Decode(
                project.Services.GetRequiredService<LocalizationDocumentStore>().CaptureFile(LocalizationJson.AudioCatalogPath).Data))
                .ResolveAssetId(baseId, "zh-CN", "en-US"), Is.EqualTo(scannedId));

            await history.RedoAsync();
            Assert.That(AudioAssetLocalizationCatalog.Parse(LocalizationJson.Decode(
                project.Services.GetRequiredService<LocalizationDocumentStore>().CaptureFile(LocalizationJson.AudioCatalogPath).Data))
                .ResolveAssetId(baseId, "zh-CN", "en-US"), Is.EqualTo(manualId));
        }
        finally { await projects.CloseAsync(); }
    }

    [Test]
    public async Task AudioLocalizationScanFillsEmptyCellsAndPreservesManualMappingsAcrossUndoRedo()
    {
        using var services = Services();
        var projects = services.GetRequiredService<IProjectService>();
        var project = await projects.CreateAsync(Path.Combine(_root, "AudioLocalizationScan"), "Audio localization",
            new DefaultProjectOptions
            {
                TargetLocale = new("en-US"),
                AvailableLocales = [new("en-US"), new("zh-CN"), new("ja-JP")]
            }.ToConfiguration(), Contracts());
        try
        {
            var files = project.Services.GetRequiredService<ProjectFileAuthoringService>();
            await files.ExecuteAsync(new(ProjectFileAction.CreateFile, [], "Assets/voice.ogg", Content: [1]));
            await files.ExecuteAsync(new(ProjectFileAction.CreateFile, [], "Assets/voice.zh-CN.ogg", Content: [2]));
            await files.ExecuteAsync(new(ProjectFileAction.CreateFile, [], "Assets/manual.ogg", Content: [3]));
            var assets = project.Services.GetRequiredService<IAssetCatalogService>();
            var baseId = assets.GetEntry("voice.ogg")!.Id!;
            var scannedZhId = assets.GetEntry("voice.zh-CN.ogg")!.Id!;
            var manualId = assets.GetEntry("manual.ogg")!.Id!;
            var authoring = project.Services.GetRequiredService<AudioLocalizationAuthoringService>();
            var history = project.Services.GetRequiredService<EditorHistories>().Content;
            await authoring.ApplyScanAsync(await authoring.ScanAsync());
            await authoring.SetCellAsync(baseId, "zh-CN", manualId);
            history.Clear();

            await files.ExecuteAsync(new(ProjectFileAction.CreateFile, [], "Assets/ja-JP/voice.ogg", Content: [4]));
            var discoveredId = assets.GetEntry("ja-JP/voice.ogg")!.Id!;

            var preview = await authoring.ScanAsync();
            Assert.That(preview.Suggestions.Single().Variants["ja-JP"], Is.EqualTo(discoveredId));
            await authoring.ApplyScanAsync(preview);

            AudioAssetLocalizationCatalog ReadCatalog() => AudioAssetLocalizationCatalog.Parse(LocalizationJson.Decode(
                project.Services.GetRequiredService<LocalizationDocumentStore>().CaptureFile(LocalizationJson.AudioCatalogPath).Data));

            Assert.That(ReadCatalog().ResolveAssetId(baseId, "zh-CN", "en-US"), Is.EqualTo(manualId));
            Assert.That(ReadCatalog().ResolveAssetId(baseId, "ja-JP", "en-US"), Is.EqualTo(discoveredId));

            await history.UndoAsync();
            Assert.That(ReadCatalog().ResolveAssetId(baseId, "zh-CN", "en-US"), Is.EqualTo(manualId));
            Assert.That(ReadCatalog().Entries.Single().Variants.ContainsKey("ja-JP"), Is.False);
            Assert.That(ReadCatalog().ResolveAssetId(baseId, "zh-CN", "en-US"), Is.Not.EqualTo(scannedZhId));

            await history.RedoAsync();
            Assert.That(ReadCatalog().ResolveAssetId(baseId, "zh-CN", "en-US"), Is.EqualTo(manualId));
            Assert.That(ReadCatalog().ResolveAssetId(baseId, "ja-JP", "en-US"), Is.EqualTo(discoveredId));
        }
        finally { await projects.CloseAsync(); }
    }
}
