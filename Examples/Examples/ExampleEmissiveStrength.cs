using System.Numerics;
using AssetManager;
using Istok.WebGPU;
using Istok.WebGPU.View;

namespace Examples;

// Chapter07/07_EmissiveStrength: compare emission multipliers 1, 2, 4, 8 and 16.
public sealed class ExampleEmissiveStrength : ExampleGLTFBase
{
    protected override string ModelPath => "Models/EmissiveStrengthTest/EmissiveStrengthTest.gltf";
    protected override string ExampleName => "EmissiveStrength";
    protected override GLTFMaterialType MaterialType => GLTFMaterialType.MetallicRoughness;
    protected override Vector3 CameraPosition => new(0, 6, -13);
    protected override Matrix4x4 ModelTransform(float time) =>
        Matrix4x4.CreateRotationY(MathF.PI) * Matrix4x4.CreateTranslation(0, 1.1f, 0);

    public ExampleEmissiveStrength(GPU instance, GPUDevice device, IWebGpuView window,
        GPUSurfaceCapabilities surfaceCapabilities, GPUSurface surface, IResourcesProvider resourcesProvider)
        : base(instance, device, window, surfaceCapabilities, surface, resourcesProvider)
    {
    }
}
