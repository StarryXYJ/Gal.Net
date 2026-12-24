namespace GalNet.Presentation.Abstractions.View;

/// <summary>A replaceable model renderer. Each frame uses top-to-bottom premultiplied RGBA pixels.</summary>
public interface ILive2DBackend : IAsyncDisposable
{
    /// <summary>Reports an unrecoverable backend failure on the rendering thread.</summary>
    event Action<Exception>? Failed;
    /// <summary>Loads a model from its local model3.json. Frames are delivered on a backend-owned thread.</summary>
    Task<ILive2DModel> LoadAsync(string modelFile, Action<Live2DFrame> onFrame, CancellationToken cancellationToken = default);
}

/// <summary>One independently controlled model instance.</summary>
public interface ILive2DModel : IAsyncDisposable
{
    Task SetExpressionAsync(string expression, CancellationToken cancellationToken = default);
    Task PlayMotionAsync(string group, int index, CancellationToken cancellationToken = default);
}

/// <summary>The receiver may retain the pixel array after the callback returns.</summary>
public sealed record Live2DFrame(int Width, int Height, byte[] Pixels);
