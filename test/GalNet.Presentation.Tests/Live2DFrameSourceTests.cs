using GalNet.Avalonia.GameView.Presentation;
using GalNet.Presentation.Abstractions.View;
using SkiaSharp;

namespace GeneralTest.Presentation;

public sealed class Live2DFrameSourceTests
{
    [Test]
    public void Published_frames_are_copied_and_replace_previous_frames()
    {
        using var source = new Live2DFrameSource();
        var pixels = new byte[] { 255, 0, 0, 255 };
        source.Publish(new Live2DFrame(1, 1, pixels));
        pixels[0] = 0;
        using (var frame = source.Frames.AcquireFrame())
            Assert.That(frame.Texture!.SkBitmap!.GetPixel(0, 0), Is.EqualTo(SKColors.Red));

        source.Publish(new Live2DFrame(1, 1, [0, 0, 255, 255]));
        using var next = source.Frames.AcquireFrame();
        Assert.That(next.Texture!.SkBitmap!.GetPixel(0, 0), Is.EqualTo(SKColors.Blue));
    }

    [Test]
    public void Invalid_frames_do_not_replace_the_current_frame()
    {
        using var source = new Live2DFrameSource();
        source.Publish(new Live2DFrame(1, 1, [255, 0, 0, 255]));
        Assert.Throws<ArgumentException>(() => source.Publish(new Live2DFrame(2, 1, [0, 0, 0, 0])));
        using var frame = source.Frames.AcquireFrame();
        Assert.That(frame.Texture!.SkBitmap!.GetPixel(0, 0), Is.EqualTo(SKColors.Red));
    }
}
