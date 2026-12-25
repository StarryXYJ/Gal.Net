using System.Runtime.InteropServices;
using OpenTK;

namespace GalNet.Live2D.CSharp;

internal sealed unsafe class EglContext : IBindingsContext, IDisposable
{
    private nint _display;
    private nint _surface;
    private nint _context;

    public EglContext(int width, int height)
    {
        try
        {
        _display = eglGetDisplay(0);
        if (_display == 0 || eglInitialize(_display, out _, out _) == 0 || eglBindAPI(0x30A0) == 0)
            throw new InvalidOperationException($"EGL initialization failed: {eglGetError():X}");
        int[] attributes = [0x3033, 1, 0x3040, 0x40, 0x3024, 8, 0x3023, 8, 0x3022, 8, 0x3021, 8, 0x3038];
        nint config = 0;
        int count = 0;
        fixed (int* values = attributes)
            if (eglChooseConfig(_display, values, &config, 1, &count) == 0 || count == 0)
                throw new InvalidOperationException($"EGL config failed: {eglGetError():X}");
        int[] dimensions = [0x3057, width, 0x3056, height, 0x3038];
        fixed (int* values = dimensions) _surface = eglCreatePbufferSurface(_display, config, values);
        int[] contextAttributes = [0x3098, 3, 0x3038];
        fixed (int* values = contextAttributes) _context = eglCreateContext(_display, config, 0, values);
        if (_surface == 0 || _context == 0 || eglMakeCurrent(_display, _surface, _surface, _context) == 0)
            throw new InvalidOperationException($"EGL context failed: {eglGetError():X}");
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public nint GetProcAddress(string name)
    {
        var utf8 = Marshal.StringToCoTaskMemUTF8(name);
        try { return eglGetProcAddress(utf8); }
        finally { Marshal.FreeCoTaskMem(utf8); }
    }

    public void Dispose()
    {
        if (_display == 0) return;
        eglMakeCurrent(_display, 0, 0, 0);
        if (_context != 0) eglDestroyContext(_display, _context);
        if (_surface != 0) eglDestroySurface(_display, _surface);
        eglTerminate(_display);
        _display = _surface = _context = 0;
    }

    [DllImport("libEGL.so")] private static extern nint eglGetDisplay(nint display);
    [DllImport("libEGL.so")] private static extern int eglInitialize(nint display, out int major, out int minor);
    [DllImport("libEGL.so")] private static extern int eglBindAPI(int api);
    [DllImport("libEGL.so")] private static extern int eglChooseConfig(nint display, int* attributes, nint* configs, int size, int* count);
    [DllImport("libEGL.so")] private static extern nint eglCreatePbufferSurface(nint display, nint config, int* attributes);
    [DllImport("libEGL.so")] private static extern nint eglCreateContext(nint display, nint config, nint share, int* attributes);
    [DllImport("libEGL.so")] private static extern int eglMakeCurrent(nint display, nint draw, nint read, nint context);
    [DllImport("libEGL.so")] private static extern int eglDestroyContext(nint display, nint context);
    [DllImport("libEGL.so")] private static extern int eglDestroySurface(nint display, nint surface);
    [DllImport("libEGL.so")] private static extern int eglTerminate(nint display);
    [DllImport("libEGL.so")] private static extern int eglGetError();
    [DllImport("libEGL.so")] private static extern nint eglGetProcAddress(nint name);
}
