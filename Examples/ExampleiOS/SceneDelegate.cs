using Examples;
using Foundation;
using Istok.WebGPU;
using Istok.WebGPU.LowLevel;
using UIKit;

namespace ExampleiOS;

[Register("SceneDelegate")]
public sealed class SceneDelegate : UIResponder, IUIWindowSceneDelegate
{
    private SdlSceneView? _view;
    private GPU? _instance;
    private GPUAdapter? _adapter;
    private GPUDevice? _device;
    private GPUSurface? _surface;
    private ExampleBase? _example;

    [Export("window")]
    public UIWindow? Window { get; set; }

    [Export("scene:willConnectToSession:options:")]
    public void WillConnect(UIScene scene, UISceneSession session, UISceneConnectionOptions options)
    {
        if (scene is not UIWindowScene windowScene || _view is not null)
            return;

        try
        {
            _view = new SdlSceneView(windowScene);
            Window = _view.Window;
            _instance = GPU.Create(WGPUInstanceFeatureName.TimedWaitAny);
            _surface = _view.CreateSurface(_instance);
            _adapter = _instance.RequestAdapter(new WGPURequestAdapterOptions
            {
                compatibleSurface = _surface.Handle
            }).GetAwaiter().GetResult();

            WGPULimits limits = new() { maxStorageBuffersPerShaderStage = 8 };
            _device = _adapter.RequestDevice(new GPUDeviceDescriptor
            {
                RequiredLimits = ref limits
            }).GetAwaiter().GetResult();

            _example = new ExampleEcsHurricaneMultithreaded(_instance, _device, _view,
                _surface.GetCapabilities(_adapter), _surface, new ResourcesProvider());
            _example.OnLoad().GetAwaiter().GetResult();
            _view.Render += _example.WindowOnRender;
            _view.FramebufferResize += _example.FramebufferResize;
            _view.Show();
        }
        catch
        {
            ReleaseScene();
            throw;
        }
    }

    [Export("sceneDidBecomeActive:")]
    public void DidBecomeActive(UIScene scene) => _view?.Resume();

    [Export("sceneWillResignActive:")]
    public void WillResignActive(UIScene scene) => _view?.Pause();

    [Export("sceneDidEnterBackground:")]
    public void DidEnterBackground(UIScene scene) => _view?.Pause();

    [Export("sceneDidDisconnect:")]
    public void DidDisconnect(UIScene scene) => ReleaseScene();

    private void ReleaseScene()
    {
        _view?.Pause();
        if (_example is not null)
        {
            if (_view is not null)
            {
                _view.Render -= _example.WindowOnRender;
                _view.FramebufferResize -= _example.FramebufferResize;
            }
            _example.Dispose();
            _example = null;
        }
        _surface?.Unconfigure();
        _surface?.Dispose();
        _surface = null;
        _device?.Dispose();
        _device = null;
        _adapter?.Dispose();
        _adapter = null;
        _instance?.Dispose();
        _instance = null;
        _view?.Dispose();
        _view = null;
        Window = null;
    }
}
