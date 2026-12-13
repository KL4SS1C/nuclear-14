using System.Numerics;
using Content.Shared._NW.Vehicles;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Maths;

namespace Content.Client._NW.Vehicles;

/// <summary>Apply CMU's SPP sheet anchors after the existing NW turret interpolation.</summary>
public sealed class NWSPPTurretVisualSystem : EntitySystem
{
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly IEyeManager _eye = default!;
    public override void Initialize()
    {
        base.Initialize();
        UpdatesAfter.Add(typeof(NWVehicleTurretSystem));
    }
    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        var query = EntityQueryEnumerator<NWSPPTurretVisualComponent, TransformComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var art, out var xf, out var sprite))
        {
            if (!TryComp<NWVehicleTurretComponent>(xf.ParentUid, out _)) continue;
            var hull = _transform.GetWorldRotation(xf.ParentUid);
            var eye = _eye.CurrentEye.Rotation;
            var facing = Cardinal(hull + eye);
            var pixels = art.Family switch
            {
                "van" => facing switch
                {
                    Direction.North => new Vector2(0, 4),
                    Direction.East => new Vector2(-6, 16),
                    Direction.West => new Vector2(6, 16),
                    _ => new Vector2(0, 15)
                },
                "apc" => facing switch
                {
                    Direction.North => new Vector2(0, 4),
                    Direction.South => new Vector2(0, 6),
                    _ => new Vector2(-1, 28)
                },
                _ => Vector2.Zero
            };
            _transform.SetLocalPositionNoLerp(uid, (-hull).RotateVec((-eye).RotateVec(pixels / 32f)));
            if (art.Family != "tank") continue;
            var direction = Cardinal(_transform.GetWorldRotation(uid) + eye);
            var barrel = direction switch
            {
                Direction.North => new Vector2(-1, 18),
                Direction.East => new Vector2(17, 12),
                Direction.West => new Vector2(-15, 13),
                _ => new Vector2(0, -35)
            };
            sprite.LayerSetOffset(1, (-direction.ToAngle()).RotateVec(barrel / 32f));
        }
    }
    private static Direction Cardinal(Angle angle)
    {
        var theta = angle.Reduced().FlipPositive().Theta;
        theta += ((Math.Floor(theta / MathHelper.PiOver2) % 2) - 0.5) * -0.05;
        return ((int) Math.Round(theta / MathHelper.PiOver2) % 4) switch
        {
            0 => Direction.South, 1 => Direction.East, 2 => Direction.North, _ => Direction.West
        };
    }
}
