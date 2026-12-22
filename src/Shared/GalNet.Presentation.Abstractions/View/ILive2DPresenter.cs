namespace GalNet.Presentation.Abstractions.View;

/// <summary>Owns model instances attached to scene layers.</summary>
public interface ILive2DPresenter
{
    Task ShowAsync(LayerRenderRequest layer, string? expression, CancellationToken cancellationToken = default);
    Task SetExpressionAsync(string handleId, string expression, CancellationToken cancellationToken = default);
    Task PlayMotionAsync(string handleId, string group, int index, CancellationToken cancellationToken = default);
}
