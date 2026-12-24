using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia.Threading;
using GalNet.Presentation.Abstractions.View;
using Live2DCSharpSDK.App;
using Live2DCSharpSDK.Framework;
using Live2DCSharpSDK.Framework.Motion;
using Live2DCSharpSDK.OpenGL;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;
using OpenTK.Windowing.Common;
using OpenTK.Windowing.Desktop;
using OpenTK.Windowing.GraphicsLibraryFramework;

namespace GalNet.Live2D.CSharp;

/// <summary>OpenGL backend using a compatible Cubism 5 R1 Core.</summary>
public sealed class CSharpLive2DBackend : ILive2DBackend
{
    private static readonly object CoreGate = new();
    private static string? _corePath;
    private static int _activeBackend;

    private readonly object _gate = new();
    private readonly BlockingCollection<Action<Exception?>> _commands = new();
    private readonly Dictionary<Model, LAppDelegateOpenGL> _models = [];
    private readonly TaskCompletionSource _stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly NativeWindow? _window;
    private readonly int _width;
    private readonly int _height;
    private bool _closing;
    private Exception? _failure;
    private Task? _disposeTask;
    public event Action<Exception>? Failed;

    /// <summary>Creates the OpenGL window on the Avalonia UI thread and moves its context to a render thread.</summary>
    public CSharpLive2DBackend(string coreLibraryPath, int width = 512, int height = 512)
    {
        if (!OperatingSystem.IsWindows() && !OperatingSystem.IsAndroid()) throw new PlatformNotSupportedException("The C# Live2D backend supports Windows and Android.");
        Dispatcher.UIThread.VerifyAccess();
        ArgumentException.ThrowIfNullOrWhiteSpace(coreLibraryPath);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        _ = checked(width * height * 4);
        if (Interlocked.CompareExchange(ref _activeBackend, 1, 0) != 0)
            throw new InvalidOperationException("Only one C# Live2D backend can use the process-wide Cubism framework at a time.");

        NativeWindow? window = null;
        try
        {
            _width = width;
            _height = height;
            if (OperatingSystem.IsWindows())
            {
                InitializeCore(Path.GetFullPath(coreLibraryPath));
                window = new NativeWindow(new NativeWindowSettings
                {
                    ClientSize = new Vector2i(width, height), StartVisible = false, AutoLoadBindings = false,
                    AlphaBits = 8, TransparentFramebuffer = true, Profile = ContextProfile.Compatability,
                    Flags = ContextFlags.Default, APIVersion = new Version(3, 3)
                });
                if (!window.HasTransparentFramebuffer)
                    throw new InvalidOperationException("A transparent OpenGL framebuffer could not be created.");
                window.Context.MakeNoneCurrent();
            }
            _window = window;
            new Thread(RenderLoop) { IsBackground = true, Name = "GalNet Live2D" }.Start();
        }
        catch
        {
            window?.Dispose();
            Volatile.Write(ref _activeBackend, 0);
            throw;
        }
    }

    public Task<ILive2DModel> LoadAsync(string modelFile, Action<Live2DFrame> onFrame, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modelFile);
        ArgumentNullException.ThrowIfNull(onFrame);
        var path = Path.GetFullPath(modelFile);
        return Enqueue<ILive2DModel>(() =>
        {
            OpenGLApi api = _window is null ? new GlesApi(_width, _height) : new FixedSizeApi(_window, _width, _height);
            var app = new LAppDelegateOpenGL(api);
            try
            {
                app.Live2dManager.LoadModel(Path.GetDirectoryName(path)!, Path.GetFileName(path));
                cancellationToken.ThrowIfCancellationRequested();
                var model = new Model(this, onFrame);
                _models.Add(model, app);
                return model;
            }
            catch
            {
                app.Dispose();
                throw;
            }
        }, cancellationToken);
    }

    public ValueTask DisposeAsync()
    {
        lock (_gate)
        {
            if (_disposeTask is not null) return new ValueTask(_disposeTask);
            _closing = true;
            if (!_commands.IsAddingCompleted) _commands.CompleteAdding();
            return new ValueTask(_disposeTask = DisposeCoreAsync());
        }
    }

    private async Task DisposeCoreAsync()
    {
        try
        {
            await _stopped.Task.ConfigureAwait(false);
            if (_window is not null) await Dispatcher.UIThread.InvokeAsync(_window.Dispose);
        }
        finally
        {
            _commands.Dispose();
            Volatile.Write(ref _activeBackend, 0);
        }
        if (_failure is not null) throw new InvalidOperationException("The Live2D render thread failed.", _failure);
    }

    private Task<T> Enqueue<T>(Func<T> work, CancellationToken cancellationToken)
    {
        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_closing, this);
            if (_failure is not null) throw new InvalidOperationException("The Live2D render thread failed.", _failure);
            _commands.Add(failure =>
            {
                if (failure is not null) { completion.TrySetException(failure); return; }
                try
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    completion.TrySetResult(work());
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    completion.TrySetCanceled(cancellationToken);
                }
                catch (Exception error) { completion.TrySetException(error); }
            }, CancellationToken.None);
        }
        return completion.Task;
    }

    private void RenderLoop()
    {
        var frameworkStarted = false;
        EglContext? egl = null;
        try
        {
            if (_window is null)
            {
                egl = new EglContext(_width, _height);
                OpenTK.Graphics.ES30.GL.LoadBindings(egl);
            }
            else
            {
                _window.Context.MakeCurrent();
                GL.LoadBindings(new GLFWBindingsContext());
            }
            if (CubismFramework.IsStarted)
                throw new InvalidOperationException("The process-wide Cubism framework is already in use.");
            frameworkStarted = CubismFramework.StartUp(new LAppAllocator(), new CubismOption { LogFunction = message => Trace.WriteLine(message), LoggingLevel = LAppDefine.CubismLoggingLevel });
            if (!frameworkStarted) throw new InvalidOperationException("The Cubism framework could not be initialized.");
            var clock = Stopwatch.StartNew();
            var previous = clock.Elapsed;
            while (!_commands.IsCompleted)
            {
                while (_commands.TryTake(out var command)) command(null);
                if (_commands.IsCompleted) break;
                var now = clock.Elapsed;
                var delta = (float)Math.Clamp((now - previous).TotalSeconds, 0, .05);
                previous = now;
                foreach (var pair in _models)
                {
                    pair.Value.Run(delta);
                    var bottomUp = new byte[checked(_width * _height * 4)];
                    if (_window is null)
                        OpenTK.Graphics.ES30.GL.ReadPixels(0, 0, _width, _height, OpenTK.Graphics.ES30.PixelFormat.Rgba, OpenTK.Graphics.ES30.PixelType.UnsignedByte, bottomUp);
                    else GL.ReadPixels(0, 0, _width, _height, PixelFormat.Rgba, PixelType.UnsignedByte, bottomUp);
                    var pixels = new byte[bottomUp.Length];
                    var rowBytes = _width * 4;
                    for (var row = 0; row < _height; row++)
                        System.Buffer.BlockCopy(bottomUp, (_height - row - 1) * rowBytes, pixels, row * rowBytes, rowBytes);
                    try { pair.Key.OnFrame(new Live2DFrame(_width, _height, pixels)); }
                    catch (Exception error) { Trace.TraceError("Live2D frame callback failed: {0}", error); }
                }
                Thread.Sleep(20);
            }
        }
        catch (Exception error)
        {
            lock (_gate)
            {
                _failure = error;
                _closing = true;
                if (!_commands.IsAddingCompleted) _commands.CompleteAdding();
            }
            while (_commands.TryTake(out var command)) command(error);
            try { Failed?.Invoke(error); }
            catch (Exception callbackError) { Trace.TraceError("Live2D failure callback failed: {0}", callbackError); }
        }
        finally
        {
            try
            {
                foreach (var app in _models.Values)
                {
                    try { app.Dispose(); }
                    catch (Exception error) { _failure ??= error; }
                }
                _models.Clear();
                if (frameworkStarted) CubismFramework.CleanUp();
            }
            catch (Exception error) { _failure ??= error; }
            finally
            {
                try { if (_window is null) egl?.Dispose(); else _window.Context.MakeNoneCurrent(); }
                catch (Exception error) { _failure ??= error; }
                _stopped.TrySetResult();
            }
        }
    }

    private static void InitializeCore(string path)
    {
        lock (CoreGate)
        {
            if (_corePath is not null)
            {
                if (!string.Equals(_corePath, path, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("A different Cubism Core library is already loaded in this process.");
                return;
            }
            var library = NativeLibrary.Load(path);
            try
            {
                if (!NativeLibrary.TryGetExport(library, "csmGetDrawableRenderOrders", out _))
                    throw new NotSupportedException("This backend requires a Cubism 5 R1-compatible Core library.");
                NativeLibrary.SetDllImportResolver(typeof(CubismFramework).Assembly,
                    (name, _, _) => name == "Live2DCubismCore" ? library : nint.Zero);
                _corePath = path;
            }
            catch { NativeLibrary.Free(library); throw; }
        }
    }

    private sealed class FixedSizeApi(NativeWindow window, int width, int height) : OpenTKApi(window)
    {
        public override void GetWindowSize(out int w, out int h) { w = width; h = height; }
    }

    private sealed class Model(CSharpLive2DBackend owner, Action<Live2DFrame> onFrame) : ILive2DModel
    {
        public Action<Live2DFrame> OnFrame { get; } = onFrame;
        private readonly object _disposeGate = new();
        private Task? _disposeTask;
        private int _disposed;

        public Task SetExpressionAsync(string expression, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(expression);
            return owner.Enqueue(() => { GetApp().Live2dManager.GetModel(0).SetExpression(expression); return true; }, cancellationToken);
        }

        public Task PlayMotionAsync(string group, int index, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(group);
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            return owner.Enqueue(() =>
            {
                if (GetApp().Live2dManager.GetModel(0).StartMotion(group, index, MotionPriority.PriorityForce) is null)
                    throw new InvalidOperationException("The Live2D motion could not be started.");
                return true;
            }, cancellationToken);
        }

        public ValueTask DisposeAsync()
        {
            lock (_disposeGate)
            {
                if (_disposeTask is not null) return new ValueTask(_disposeTask);
                Volatile.Write(ref _disposed, 1);
                lock (owner._gate)
                {
                    _disposeTask = owner._closing ? owner._disposeTask ?? owner._stopped.Task : owner.Enqueue(() =>
                    {
                        if (owner._models.Remove(this, out var app)) app.Dispose();
                        return true;
                    }, CancellationToken.None);
                }
                return new ValueTask(_disposeTask);
            }
        }

        private LAppDelegateOpenGL GetApp()
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0 || !owner._models.TryGetValue(this, out _), this);
            return owner._models[this];
        }
    }
}
