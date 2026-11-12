using AssetManager;
using DefaultEcs;
using DefaultEcs.Threading;
using Examples.EcsHurricane;
using Istok.WebGPU;
using Istok.WebGPU.View;

namespace Examples;

/// <summary>The same hurricane, with entity transforms evaluated in parallel on the CPU.</summary>
public sealed class ExampleEcsHurricaneMultithreaded : ExampleEcsHurricane
{
    private DefaultParallelRunner? _runner;

    /// <summary>Total parallelism, including the calling thread. Defaults to the logical CPU count.</summary>
    public int DegreeOfParallelism { get; }

    public ExampleEcsHurricaneMultithreaded(GPU instance, GPUDevice device, IWebGpuView window,
        GPUSurfaceCapabilities surfaceCapabilities, GPUSurface surface, IResourcesProvider resourcesProvider,
        int? degreeOfParallelism = null)
        : base(instance, device, window, surfaceCapabilities, surface, resourcesProvider)
    {
        DegreeOfParallelism = degreeOfParallelism ?? Environment.ProcessorCount;
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(DegreeOfParallelism);
    }

    protected override HurricaneSystem CreateHurricaneSystem(EntitySet entities)
    {
        // Reuse workers across frames. No entity/component structure changes occur during Update.
        _runner ??= new DefaultParallelRunner(DegreeOfParallelism);
        return new HurricaneSystem(entities, _runner);
    }

    public override void Dispose()
    {
        try
        {
            base.Dispose();
        }
        finally
        {
            _runner?.Dispose();
            _runner = null;
        }
    }
}
