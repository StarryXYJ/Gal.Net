using OpenTK.Windowing.GraphicsLibraryFramework;

namespace GalNet.Live2D.CSharp;

/// <summary>Owns a hidden GLFW window; create and destroy it on the UI thread.</summary>
internal sealed unsafe class GlfwContext : IDisposable
{
    private Window* _window;

    public GlfwContext(int width, int height)
    {
        if (!GLFW.Init()) throw new InvalidOperationException("Could not initialize GLFW.");
        GLFW.DefaultWindowHints();
        try
        {
            GLFW.WindowHint(WindowHintBool.Visible, false);
            GLFW.WindowHint(WindowHintBool.TransparentFramebuffer, true);
            GLFW.WindowHint(WindowHintInt.AlphaBits, 8);
            GLFW.WindowHint(WindowHintInt.ContextVersionMajor, 3);
            GLFW.WindowHint(WindowHintInt.ContextVersionMinor, 3);
            GLFW.WindowHint(WindowHintOpenGlProfile.OpenGlProfile, OpenGlProfile.Compat);
            _window = GLFW.CreateWindow(width, height, "GalNet Live2D", null, null);
            if (_window == null) throw new InvalidOperationException("Could not create the Live2D OpenGL context.");
            if (!GLFW.GetWindowAttrib(_window, WindowAttributeGetBool.TransparentFramebuffer))
                throw new InvalidOperationException("A transparent OpenGL framebuffer could not be created.");
        }
        catch
        {
            Dispose();
            throw;
        }
        finally { GLFW.DefaultWindowHints(); }
    }

    public void MakeCurrent() => GLFW.MakeContextCurrent(_window);
    public void MakeNoneCurrent() => GLFW.MakeContextCurrent(null);

    public void Dispose()
    {
        if (_window == null) return;
        GLFW.DestroyWindow(_window);
        _window = null;
        // GLFW is process-global; another OpenTK consumer may also be using it.
    }
}
