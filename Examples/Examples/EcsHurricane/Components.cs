using System.Numerics;
using System.Runtime.InteropServices;

namespace Examples.EcsHurricane;

/// <summary>The cube's complete transform, copied to GPU memory each frame.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct WorldPosition
{
    public Matrix4x4 Value;
}

/// <summary>Immutable initial height, orbit radius and color of a hurricane particle.</summary>
public readonly struct StartParams(float height, float radius, Vector4 color)
{
    public readonly float Height = height;
    public readonly float Radius = radius;
    public readonly Vector4 Color = color;
}
