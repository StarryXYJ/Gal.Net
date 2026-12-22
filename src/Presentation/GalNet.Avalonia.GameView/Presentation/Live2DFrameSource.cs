using System.Runtime.InteropServices;
using GalNet.Presentation.Abstractions.View;
using GalNet.Rendering.Scene;
using SkiaSharp;

namespace GalNet.Avalonia.GameView.Presentation;

/// <summary>Converts backend frames into the scene pipeline's independently owned texture source.</summary>
public sealed class Live2DFrameSource : IDisposable
{
    public SceneFrameSource Frames { get; } = new();

    public void Publish(Live2DFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        if (frame.Width <= 0 || frame.Height <= 0 || frame.Pixels is null
            || (long)frame.Width * frame.Height * 4 != frame.Pixels.LongLength)
            throw new ArgumentException("Live2D frame dimensions and pixel length do not match.", nameof(frame));
        var bitmap = new SKBitmap(new SKImageInfo(frame.Width, frame.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
        try
        {
            Marshal.Copy(frame.Pixels, 0, bitmap.GetPixels(), frame.Pixels.Length);
        }
        catch
        {
            bitmap.Dispose();
            throw;
        }
        Frames.Publish(bitmap);
    }

    public void Dispose() => Frames.Dispose();
}
