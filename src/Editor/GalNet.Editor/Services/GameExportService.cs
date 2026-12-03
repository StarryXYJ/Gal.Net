using System.Threading;
using System.Threading.Tasks;
using GalNet.Contracts.Builtins.Gallery;
using GalNet.Core.Assets;
using GalNet.Core.Entry;
using GalNet.Assets;
using GalNet.Editor.Abstraction.Services;
using GalNet.Editor.Services.Interfaces;
using GalNet.Editor.Shared.Services;
using Microsoft.Extensions.DependencyInjection;

namespace GalNet.Editor.Services;

public sealed class GameExportService(
    IProjectService projects,
    IResourceTypeCatalog resourceTypes,
    IGalleryTypeCatalog galleryTypes,
    IBuildComposeProcessRunner? buildRunner = null) : IGameExportService
{
    public Task<GameExportResult> ExportAsync(string outputDirectory, CancellationToken cancellationToken = default)
        => ExportContentAsync(outputDirectory, directory: false, cancellationToken);

    public Task<GameExportResult> ExportDirectoryAsync(string outputDirectory, CancellationToken cancellationToken = default)
        => ExportContentAsync(outputDirectory, directory: true, cancellationToken);

    public async Task<GameExportResult> ExportApplicationAsync(BuildComposeRequest request, CancellationToken cancellationToken = default)
    {
        var project = projects.Current;
        if (project is null) return GameExportResult.Failed("Open a project before exporting.");
        var output = Path.GetFullPath(request.Output);
        FileSystemPaths.RequireNoLinks(output, "Build output cannot traverse links.");
        if (FileSystemPaths.IsSameOrChild(output, project.RootPath)) throw new InvalidDataException("Output must be outside the game project.");
        var stage = Path.Combine(Path.GetDirectoryName(output)!, ".game-content-" + Guid.NewGuid().ToString("N"));
        try
        {
            await project.Services.GetRequiredService<IProjectContentSession>().SaveAsync(cancellationToken);
            using (await project.Services.GetRequiredService<GalNet.Editor.History.EditorHistories>().Content
                       .AcquireCaptureAsync(cancellationToken: cancellationToken))
            {
                if (!ReferenceEquals(project, projects.Current)) return GameExportResult.Failed("The project was closed.");
                var catalog = project.Services.GetRequiredService<IEntryCatalog>();
                var exported = await Task.Run(() => GamePackageExporter.ExportDirectoryAsync(project.Id, project.Name, project.RootPath, stage,
                    resourceTypes, galleryTypes, catalog, project.Configurations, cancellationToken), cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                if (!exported.Success) return GameExportResult.Failed(exported.Error ?? "Game content export failed.");
            }
            var result = await Task.Run(() => new BuildComposeService(buildRunner).BuildAsync(request with { Content = stage }, cancellationToken), cancellationToken);
            if (result.Success && result.Data is BuildComposeReport { Distribution: { } distribution })
                return GameExportResult.Succeeded(distribution.PackagePath);
            var message = string.Join(Environment.NewLine, result.Diagnostics.Select(diagnostic => diagnostic.Message));
            if (result.Data is BuildComposeReport report) message += $"{Environment.NewLine}{report.LogDirectory}";
            return GameExportResult.Failed(message);
        }
        finally { if (Directory.Exists(stage)) Directory.Delete(stage, recursive: true); }
    }

    private async Task<GameExportResult> ExportContentAsync(string outputDirectory, bool directory, CancellationToken cancellationToken)
    {
        var project = projects.Current;
        if (project is null) return GameExportResult.Failed("Open a project before exporting.");
        await project.Services.GetRequiredService<IProjectContentSession>().SaveAsync(cancellationToken);
        using var capture = await project.Services.GetRequiredService<GalNet.Editor.History.EditorHistories>().Content
            .AcquireCaptureAsync(cancellationToken: cancellationToken);
        if (!ReferenceEquals(project, projects.Current)) return GameExportResult.Failed("The project was closed.");
        var catalog = project.Services.GetRequiredService<IEntryCatalog>();
        return await Task.Run(async () =>
        {
            if (directory)
            {
                var result = await GamePackageExporter.ExportDirectoryAsync(project.Id, project.Name, project.RootPath, outputDirectory,
                    resourceTypes, galleryTypes, catalog, project.Configurations, cancellationToken);
                return new GameExportResult(result.Success, result.ContentDirectory, result.Error);
            }
            else
            {
                var result = await GamePackageExporter.ExportAsync(project.Id, project.Name, project.RootPath, outputDirectory,
                    resourceTypes, galleryTypes, catalog, project.Configurations, cancellationToken);
                return new GameExportResult(result.Success, result.PackagePath, result.Error);
            }
        }, cancellationToken);
    }
}
