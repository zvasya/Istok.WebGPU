using System.Numerics;
using DefaultEcs;
using DefaultEcs.System;
using DefaultEcs.Threading;

namespace Examples.EcsHurricane;

/// <summary>Evaluates transforms from initial parameters and absolute time in seconds.</summary>
public sealed class HurricaneSystem : AEntitySetSystem<float>
{
	public const float HurricaneHeight = 140.0f;
	public const float CubeSize = 0.55f;

	public HurricaneSystem(EntitySet entities) : base(entities, useBuffer: false)
	{
	}

	public HurricaneSystem(EntitySet entities, IParallelRunner runner)
		: base(entities, runner, minEntityCountByRunnerIndex: 1_000)
	{
	}

	protected override void Update(float time, in Entity entity)
	{
		ref readonly var start = ref entity.Get<StartParams>();

		// Recycle particles from the top back to the base, without accumulating drift.
		float height = (start.Height + time * 7.0f) % HurricaneHeight;
		float progress = height / HurricaneHeight;
		// Initial height/radius also supply a deterministic angular phase; no third component.
		float angle = start.Height * 2.3999632f + start.Radius * 1.7f
		                                        + time * (1.4f + 18.0f / (start.Radius + 8.0f));
		float initialProgress = start.Height / HurricaneHeight;
		float radius = start.Radius * (0.25f + 0.75f * progress) / (0.25f + 0.75f * initialProgress)
		               * (1.0f + 0.04f * (MathF.Sin(time * 1.7f + start.Height) - MathF.Sin(start.Height)));
		float sway = progress * progress * 9.0f;
		var position = new Vector3(
			radius * MathF.Cos(angle) + sway * MathF.Sin(time * 0.35f),
			height,
			radius * MathF.Sin(angle) + sway * MathF.Sin(time * 0.27f));

		// Use scalar MathF.Sin/Cos to avoid .NET 11 iOS/CoreCLR performance problem.
		var transform = CreateTransform(angle, time * 0.9f + start.Height, angle * 0.7f, position);
		// Default variant based on System.Numerics:
		// var transform = Matrix4x4.CreateScale(CubeSize)
		//                 * Matrix4x4.CreateFromYawPitchRoll(angle, time * 0.9f + start.Height, angle * 0.7f);
		// transform.Translation = position;

		entity.Get<WorldPosition>().Value = transform;
	}

	/// <summary>Uniform scale * yaw/pitch/roll rotation, followed by world translation.</summary>
	internal static Matrix4x4 CreateTransform(float yaw, float pitch, float roll, Vector3 position)
	{
		float sy = MathF.Sin(yaw * 0.5f);
		float cy = MathF.Cos(yaw * 0.5f);
		float sp = MathF.Sin(pitch * 0.5f);
		float cp = MathF.Cos(pitch * 0.5f);
		float sr = MathF.Sin(roll * 0.5f);
		float cr = MathF.Cos(roll * 0.5f);

		// Same quaternion convention as System.Numerics: yaw Y, pitch X, roll Z.
		float x = cy * sp * cr + sy * cp * sr;
		float y = sy * cp * cr - cy * sp * sr;
		float z = cy * cp * sr - sy * sp * cr;
		float w = cy * cp * cr + sy * sp * sr;
		float xx = x * x;
		float yy = y * y;
		float zz = z * z;
		float xy = x * y;
		float xz = x * z;
		float yz = y * z;
		float wx = w * x;
		float wy = w * y;
		float wz = w * z;

		// The left-hand scale is diagonal: scale the rotation's 3x3 block
		// directly instead of multiplying two complete 4x4 matrices.
		return new Matrix4x4
		{
			M11 = CubeSize * (1 - 2 * (yy + zz)),
			M12 = CubeSize * (2 * (xy + wz)),
			M13 = CubeSize * (2 * (xz - wy)),
			M21 = CubeSize * (2 * (xy - wz)),
			M22 = CubeSize * (1 - 2 * (zz + xx)),
			M23 = CubeSize * (2 * (yz + wx)),
			M31 = CubeSize * (2 * (xz + wy)),
			M32 = CubeSize * (2 * (yz - wx)),
			M33 = CubeSize * (1 - 2 * (yy + xx)),
			M41 = position.X,
			M42 = position.Y,
			M43 = position.Z,
			M44 = 1,
		};
	}
}