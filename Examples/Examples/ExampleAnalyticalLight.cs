using System.Numerics;
using AssetManager;
using Istok.WebGPU;
using Istok.WebGPU.View;

namespace Examples;

// Chapter07/08_AnalyticalLight: glTF punctual lights and a transmissive lamp shade.
public sealed class ExampleAnalyticalLight : ExampleGLTFBase
{
    protected override string ModelPath => "Models/LightsPunctualLamp/LightsPunctualLamp.gltf";
    protected override string ExampleName => "AnalyticalLight";
    protected override GLTFMaterialType MaterialType => GLTFMaterialType.AnalyticalLight;
    protected override Vector3 CameraPosition => new(0, 3.5f, -5);
    // Photometric scene lights are much brighter than the uncalibrated IBL maps.
    // Six stops of display exposure retain the paper shade; glTF intensities remain unchanged.
    protected override float DisplayExposure => 1f / 64;
    protected override Vector3 CameraTarget => new(0, 2, 0);
    protected override Matrix4x4 ModelTransform(float time) =>
        Matrix4x4.CreateRotationY(MathF.PI) * Matrix4x4.CreateTranslation(0, 1.1f, 0);

    public ExampleAnalyticalLight(GPU instance, GPUDevice device, IWebGpuView window,
        GPUSurfaceCapabilities surfaceCapabilities, GPUSurface surface, IResourcesProvider resourcesProvider)
        : base(instance, device, window, surfaceCapabilities, surface, resourcesProvider) { }
}
