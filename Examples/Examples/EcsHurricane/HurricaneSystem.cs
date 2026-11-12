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

        var transform = Matrix4x4.CreateScale(CubeSize)
            * Matrix4x4.CreateFromYawPitchRoll(angle, time * 0.9f + start.Height, angle * 0.7f);
        transform.Translation = position;
        entity.Get<WorldPosition>().Value = transform;
    }
}
