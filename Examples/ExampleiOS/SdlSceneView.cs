using CoreAnimation;
using Foundation;
using Istok.WebGPU;
using Istok.WebGPU.LowLevel;
using Istok.WebGPU.View;
using ObjCRuntime;
using Silk.NET.Core.Loader;
using Silk.NET.Maths;
using Silk.NET.SDL;
using UIKit;
using static Istok.WebGPU.LowLevel.WebGPUNative;
using SdlWindow = Silk.NET.SDL.Window;

namespace ExampleiOS;

// UIKit owns the application/run loop. SDL owns the window, controller and Metal view.
// Deliberately bypass SilkMobile.RunApp and IView.Run, which own the legacy app lifecycle.
internal sealed unsafe class SdlSceneView : IDisposable, IWebGpuView
{
    private readonly Sdl _sdl;
    private SdlWindow* _window;
    private void* _metalView;
    private CADisplayLink? _displayLink;
    private double _lastTimestamp;
    private Vector2D<int> _framebufferSize;
    private bool _videoInitialized;
    private bool _disposed;

    public UIWindow Window { get; private set; } = null!;
    public Vector2D<int> Size
    {
        get
        {
            int width, height;
            _sdl.GetWindowSize(_window, &width, &height);
            return new(width, height);
        }
    }

    public Vector2D<int> FramebufferSize
    {
        get
        {
            int width, height;
            _sdl.MetalGetDrawableSize(_window, &width, &height);
            return new(width, height);
        }
    }

    public event Action<double>? Render;
    public event Action<Vector2D<int>>? FramebufferResize;

    public SdlSceneView(UIWindowScene scene)
    {
        SearchPathContainer.Platform = UnderlyingPlatform.IOS;
        _sdl = Sdl.GetApi();
        try
        {
            _sdl.SetMainReady();
            if (_sdl.Init(Sdl.InitVideo | Sdl.InitEvents) != 0)
                throw SdlError("SDL_Init");
            _videoInitialized = true;

            // Keep the SDL window hidden until it belongs to the connecting scene.
            var bounds = OperatingSystem.IsIOSVersionAtLeast(26)
                ? scene.EffectiveGeometry.CoordinateSpace.Bounds
                : scene.CoordinateSpace.Bounds;
            _window = _sdl.CreateWindow("Istok.WebGPU", 0, 0,
                (int)bounds.Width, (int)bounds.Height,
                (uint)(WindowFlags.Hidden | WindowFlags.Borderless | WindowFlags.Resizable | WindowFlags.AllowHighdpi));
            if (_window is null)
                throw SdlError("SDL_CreateWindow");

            SysWMInfo info = default;
            _sdl.GetVersion(&info.Version);
            if (!_sdl.GetWindowWMInfo(_window, &info))
                throw SdlError("SDL_GetWindowWMInfo");

            Window = Runtime.GetNSObject<UIWindow>((nint)info.Info.UIKit.Window)
                ?? throw new InvalidOperationException("SDL did not return a UIKit window.");
            Window.WindowScene = scene;
            Window.Frame = bounds;

            _metalView = _sdl.MetalCreateView(_window);
            if (_metalView is null)
                throw SdlError("SDL_Metal_CreateView");

            Window.RootViewController!.View!.SetNeedsLayout();
            Window.RootViewController.View.LayoutIfNeeded();
            _framebufferSize = FramebufferSize;
            _displayLink = CADisplayLink.Create(Tick);
            _displayLink.PreferredFrameRateRange = new CAFrameRateRange
            {
                Minimum = 60, Maximum = 60, Preferred = 60
            };
            _displayLink.Paused = true;
            _displayLink.AddToRunLoop(NSRunLoop.Main, NSRunLoopMode.Common);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public GPUSurface CreateSurface(GPU instance)
    {
        void* layer = _sdl.MetalGetLayer(_metalView);
        if (layer is null)
            throw SdlError("SDL_Metal_GetLayer");
        WGPUSurfaceSourceMetalLayer metal = new()
        {
            chain = new ChainedStruct { sType = WGPUSType.SurfaceSourceMetalLayer },
            layer = layer
        };
        WGPUSurfaceDescriptor descriptor = new() { nextInChain = &metal.chain };
        var surface = wgpuInstanceCreateSurface(instance.Instance, &descriptor);
        if (surface.Handle == IntPtr.Zero)
            throw new InvalidOperationException("WebGPU could not create the SDL Metal surface.");
        return new GPUSurface(surface, null, false);
    }

    public void Resume()
    {
        _lastTimestamp = 0;
        if (_displayLink is not null)
            _displayLink.Paused = false;
    }

    public void Show()
    {
        _sdl.ShowWindow(_window);
        Window.MakeKeyAndVisible();
    }

    public void Pause()
    {
        if (_displayLink is not null)
            _displayLink.Paused = true;
        _lastTimestamp = 0;
    }

    private void Tick()
    {
        if (_window is null || _displayLink is null || _displayLink.Paused)
            return;

        // UIKit already dispatches native events. PollEvent/PumpEvents would run
        // a nested UIKit run loop inside this display-link callback on SDL2.
        Event evt;
        while (_sdl.PeepEvents(&evt, 1, Eventaction.Getevent,
                   (uint)EventType.Firstevent, (uint)EventType.Lastevent) > 0)
        {
            if (evt.Type == (uint)EventType.Quit)
            {
                Pause();
                return;
            }
        }

        var size = FramebufferSize;
        if (size.X <= 0 || size.Y <= 0)
            return;
        if (size != _framebufferSize)
        {
            _framebufferSize = size;
            FramebufferResize?.Invoke(size);
        }

        double timestamp = _displayLink.Timestamp;
        double delta = _lastTimestamp == 0 ? _displayLink.Duration : timestamp - _lastTimestamp;
        _lastTimestamp = timestamp;
        Render?.Invoke(delta);
    }

    // WebGPU presents the surface; there is no OpenGL swapchain to swap.
    public void SwapBuffers() { }

    private InvalidOperationException SdlError(string operation)
        => new($"{operation}: {_sdl.GetErrorS()}");

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _displayLink?.Invalidate();
        _displayLink?.Dispose();
        _displayLink = null;
        if (_metalView is not null)
        {
            _sdl.MetalDestroyView(_metalView);
            _metalView = null;
        }
        if (_window is not null)
        {
            _sdl.DestroyWindow(_window);
            _window = null;
        }
        if (_videoInitialized)
            _sdl.QuitSubSystem(Sdl.InitVideo | Sdl.InitEvents);
        _sdl.Dispose();
    }
}
