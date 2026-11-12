using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using AssetManager;
using DefaultEcs;
using Examples.EcsHurricane;
using Istok.WebGPU;
using Istok.WebGPU.LowLevel;
using Istok.WebGPU.View;
using Silk.NET.Maths;
using static Istok.WebGPU.LowLevel.WebGPUNative;

namespace Examples;

public class ExampleEcsHurricane : ExampleBase
{
    public const int NumCubes = 100_000;
    private const WGPUTextureFormat DepthFormat = WGPUTextureFormat.Depth32Float;

    private World _world = null!;
    private EntitySet _entities = null!;
    private HurricaneSystem _hurricane = null!;
    private readonly WorldPosition[] _worldPositions = new WorldPosition[NumCubes];
    private readonly Stopwatch _timer = new();
    private GPUShaderModule _shader = null!;
    private GPURenderPipeline _pipeline = null!;
    private GPUBuffer _worldPositionsBuffer = null!;
    private GPUBuffer _colorsBuffer = null!;
    private GPUBuffer _perFrameBuffer = null!;
    private GPUBindGroup _bindGroup = null!;
    private GPUTexture? _depthTexture;
    private GPUTextureView? _depthTextureView;

    [StructLayout(LayoutKind.Sequential)]
    private struct PerFrameData
    {
        public Matrix4x4 ViewProjection;
    }

    public ExampleEcsHurricane(GPU instance, GPUDevice device, IWebGpuView window,
        GPUSurfaceCapabilities surfaceCapabilities, GPUSurface surface, IResourcesProvider resourcesProvider)
        : base(instance, device, window, surfaceCapabilities, surface, resourcesProvider)
    {
    }

    public override async Task OnLoad()
    {
        string code = await _ResourcesProvider.LoadTextAsync("Shaders/example_ecs_hurricane.wgsl");
        if (string.IsNullOrWhiteSpace(code))
            throw new ArgumentException("ECS hurricane shader source must not be empty.");

        CreateEntities();
        _shader = _device.CreateShaderModule(new GPUShaderModuleDescriptor { Code = code });
        unsafe
        {
            var depthState = new WGPUDepthStencilState
            {
                format = DepthFormat,
                depthWriteEnabled = WGPUOptionalBool.True,
                depthCompare = WGPUCompareFunction.Less,
            };
            _pipeline = _device.CreateRenderPipeline(new GPURenderPipelineDescriptor
            {
                Layout = GPUPipelineLayout.Auto,
                Vertex = new GPUVertexState { Module = _shader, EntryPoint = "vs_main" },
                Fragment = new GPUFragmentState
                {
                    Module = _shader,
                    EntryPoint = "fs_main",
                    Targets = [new GPUColorTargetState
                    {
                        Format = SurfaceFormat(),
                        Blend = GPUBlendState.Opaque,
                        WriteMask = WGPUColorWriteMask.All,
                    }],
                },
                Primitive = new GPUPrimitiveState { Topology = WGPUPrimitiveTopology.TriangleList },
                DepthStencil = ref depthState,
            });
            _worldPositionsBuffer = _device.CreateBuffer(new GPUBufferDescriptor
            {
                Label = "ECS hurricane: WorldPosition matrices",
                Size = (ulong)NumCubes * (ulong)sizeof(WorldPosition),
                Usage = WGPUBufferUsage.Storage | WGPUBufferUsage.CopyDst,
            });
            _colorsBuffer = _device.CreateBuffer(new GPUBufferDescriptor
            {
                Label = "ECS hurricane: immutable StartParams colors",
                Size = (ulong)NumCubes * (ulong)sizeof(Vector4),
                Usage = WGPUBufferUsage.Storage,
                MappedAtCreation = true,
            });
            // This example creates its entities once: the set's instance order stays fixed.
            // Both colors and matrices use that same entity order, not component-pool order.
            Span<Vector4> colors = _colorsBuffer.GetMappedRange<Vector4>(0, NumCubes);
            ReadOnlySpan<Entity> entities = _entities.GetEntities();
            for (int i = 0; i < entities.Length; i++)
                colors[i] = entities[i].Get<StartParams>().Color;
            _colorsBuffer.Unmap();

            _perFrameBuffer = _device.CreateBuffer(new GPUBufferDescriptor
            {
                Label = "ECS hurricane: view projection",
                Size = (ulong)sizeof(PerFrameData),
                Usage = WGPUBufferUsage.Uniform | WGPUBufferUsage.CopyDst,
            });
            using var layout = _pipeline.GetBindGroupLayout(0);
            _bindGroup = _device.CreateBindGroup(new GPUBindGroupDescriptor
            {
                Layout = layout,
                Entries =
                [
                    new WGPUBindGroupEntry { binding = 0, buffer = _perFrameBuffer, size = _perFrameBuffer.Size },
                    new WGPUBindGroupEntry { binding = 1, buffer = _worldPositionsBuffer, size = _worldPositionsBuffer.Size },
                    new WGPUBindGroupEntry { binding = 2, buffer = _colorsBuffer, size = _colorsBuffer.Size },
                ],
            });
        }
        CreateSwapchain();
        _timer.Restart();
    }

    private void CreateEntities()
    {
        _world = new World(NumCubes);
        _world.SetMaxCapacity<WorldPosition>(NumCubes);
        _world.SetMaxCapacity<StartParams>(NumCubes);
        var random = new Random(0);
        for (int i = 0; i < NumCubes; i++)
        {
            float height = random.NextSingle() * HurricaneSystem.HurricaneHeight;
            float radius = (8.0f + 42.0f * MathF.Sqrt(random.NextSingle()))
                * (0.25f + 0.75f * height / HurricaneSystem.HurricaneHeight);
            var color = Vector4.Lerp(
                new Vector4(0.12f, 0.65f, 1.0f, 1.0f),
                new Vector4(1.0f, 0.55f, 0.12f, 1.0f), random.NextSingle());
            var entity = _world.CreateEntity();
            entity.Set(new StartParams(height, radius, color));
            entity.Set(new WorldPosition { Value = Matrix4x4.Identity });
        }
        _entities = _world.GetEntities().With<StartParams>().With<WorldPosition>().AsSet();
        _hurricane = CreateHurricaneSystem(_entities);
        _hurricane.Update(0.0f);
    }

    protected virtual HurricaneSystem CreateHurricaneSystem(EntitySet entities) => new(entities);

    private WGPUTextureFormat SurfaceFormat() =>
        _SurfaceCapabilities.Formats.FirstOrDefault(format => !format.IsSRGB(), _SurfaceCapabilities.Formats[0]);

    private void CreateSwapchain()
    {
        var (width, height) = GetFramebufferSizeInPixel();
        if (width <= 0 || height <= 0) return;
        _Surface.Configure(new GPUSurfaceConfiguration
        {
            Device = _device,
            Usage = WGPUTextureUsage.RenderAttachment,
            Format = SurfaceFormat(),
            PresentMode = WGPUPresentMode.Fifo,
            AlphaMode = _SurfaceCapabilities.AlphaModes[0],
            Width = (uint)width,
            Height = (uint)height,
        });
        _depthTextureView?.Dispose();
        _depthTexture?.Dispose();
        _depthTexture = _device.CreateTexture(new GPUTextureDescriptor
        {
            Label = "ECS hurricane: depth",
            Size = new WGPUExtent3D { width = (uint)width, height = (uint)height, depthOrArrayLayers = 1 },
            Dimension = WGPUTextureDimension.D2D,
            Format = DepthFormat,
            Usage = WGPUTextureUsage.RenderAttachment,
        });
        _depthTextureView = _depthTexture.CreateView();
    }

    public override unsafe void WindowOnRender(double delta)
    {
        var (width, height) = GetFramebufferSizeInPixel();
        if (width <= 0 || height <= 0 || _depthTexture == null) return;
        var surfaceTexture = _Surface.GetCurrentTexture();
        switch (surfaceTexture.status)
        {
            case WGPUSurfaceGetCurrentTextureStatus.SuccessOptimal:
            case WGPUSurfaceGetCurrentTextureStatus.SuccessSuboptimal:
                break;
            case WGPUSurfaceGetCurrentTextureStatus.Outdated:
            case WGPUSurfaceGetCurrentTextureStatus.Lost:
                if (surfaceTexture.texture != WGPUTexture.Null) wgpuTextureRelease(surfaceTexture.texture);
                CreateSwapchain();
                return;
            default:
                if (surfaceTexture.texture != WGPUTexture.Null) wgpuTextureRelease(surfaceTexture.texture);
                return;
        }
        using var texture = new GPUTexture(surfaceTexture.texture, null);
        using var view = texture.CreateView();
        float time = (float)_timer.Elapsed.TotalSeconds;
        // Update is synchronous, including when a parallel runner is used:
        // all entity writes complete before the render thread reads their matrices.
        _hurricane.Update(time);

        // Gather ECS transforms into one reusable, tightly packed array (64 bytes per cube).
        ReadOnlySpan<Entity> entities = _entities.GetEntities();
        for (int i = 0; i < entities.Length; i++)
            _worldPositions[i] = entities[i].Get<WorldPosition>();
        fixed (WorldPosition* positions = _worldPositions)
        {
            _device.Queue.WriteBuffer(_worldPositionsBuffer, 0, positions,
                (nuint)(entities.Length * sizeof(WorldPosition)));
        }
        var eye = new Vector3(MathF.Sin(time * 0.06f) * 220.0f, 100.0f, MathF.Cos(time * 0.06f) * 220.0f);
        var camera = Matrix4x4.CreateLookAt(eye, new Vector3(0, 65, 0), Vector3.UnitY);
        var projection = Matrix4x4.CreatePerspectiveFieldOfView(MathF.PI / 3, (float)width / height, 0.2f, 600.0f);
        // System.Numerics row-major bytes become WGSL columns, matching the existing examples.
        var perFrame = new PerFrameData { ViewProjection = camera * projection };
        _device.Queue.WriteBuffer(_perFrameBuffer, 0, &perFrame, (nuint)sizeof(PerFrameData));

        using var encoder = _device.CreateCommandEncoder();
        var depthAttachment = new WGPURenderPassDepthStencilAttachment
        {
            view = _depthTextureView!,
            depthLoadOp = WGPULoadOp.Clear,
            depthStoreOp = WGPUStoreOp.Store,
            depthClearValue = 1,
        };
        using var pass = encoder.BeginRenderPass(new GPURenderPassDescriptor
        {
            ColorAttachments = [new WGPURenderPassColorAttachment
            {
                view = view,
                loadOp = WGPULoadOp.Clear,
                storeOp = WGPUStoreOp.Store,
                clearValue = new WGPUColor { r = 0.015, g = 0.025, b = 0.045, a = 1 },
                depthSlice = DepthSliceUndefined,
            }],
            DepthStencilAttachment = ref depthAttachment,
        });
        pass.SetPipeline(_pipeline);
        pass.SetBindGroup(0, _bindGroup);
        pass.Draw(36, (uint)entities.Length, 0, 0);
        pass.End();
        using var commands = encoder.Finish();
        _device.Queue.Submit(commands);
        _Surface.Present();
        _Window.SwapBuffers();
    }

    public override void FramebufferResize(Vector2D<int> size) => CreateSwapchain();

    public override void Dispose()
    {
        _timer.Stop();
        _hurricane?.Dispose(); // Owns the EntitySet.
        _world?.Dispose();
        _bindGroup?.Dispose();
        _pipeline?.Dispose();
        _shader?.Dispose();
        _worldPositionsBuffer?.Dispose();
        _colorsBuffer?.Dispose();
        _perFrameBuffer?.Dispose();
        _depthTextureView?.Dispose();
        _depthTexture?.Dispose();
    }
}
