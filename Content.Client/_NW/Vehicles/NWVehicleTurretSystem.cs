using System.Numerics;
using Content.Shared._NW.Vehicles;
using Content.Shared.CombatMode;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.Client._NW.Vehicles;

/// <summary>Continuous cursor input and local, independently rotated turret sprites.</summary>
public sealed class NWVehicleTurretSystem : EntitySystem
{
    [Dependency] private readonly IPlayerManager _player = default!;
    [Dependency] private readonly IInputManager _input = default!;
    [Dependency] private readonly IEyeManager _eye = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly SharedGunSystem _guns = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly SpriteSystem _sprites = default!;
    private readonly Dictionary<EntityUid, EntityUid> _visuals = new();
    private readonly Dictionary<EntityUid, Angle> _yaw = new();
    private TimeSpan _nextAim;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<NWVehicleTurretComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnShutdown(Entity<NWVehicleTurretComponent> ent, ref ComponentShutdown args)
    {
        if (_visuals.Remove(ent.Owner, out var visual) && Exists(visual)) QueueDel(visual);
        _yaw.Remove(ent.Owner);
    }

    private readonly List<EntityUid> _jeepFlashes = new();

    private EntityUid GetVisual(EntityUid hull, NWVehicleTurretComponent turret)
    {
        if (_visuals.TryGetValue(hull, out var visual) && !TerminatingOrDeleted(visual))
            return visual;

        var origin = new EntityCoordinates(hull, Vector2.Zero);
        visual = turret.Visual.Id == "NWJeepMountVisual"
            ? SpawnAttachedTo(turret.Visual, origin)
            : Spawn(turret.Visual, origin);
        _visuals[hull] = visual;
        _yaw[hull] = turret.WorldYaw;
        return visual;
    }

    // Local to the rendered RSI, so the existing pivot, interpolation and eye
    // transform are applied exactly once. The effect art starts at its left edge.
    internal static Vector2 JeepFlashOffset(Direction frame)
    {
        var tip = frame switch
        {
            Direction.South => new Vector2(0, -21),
            Direction.North => new Vector2(0, 25),
            Direction.East => new Vector2(22, 2),
            Direction.West => new Vector2(-22, 2),
            Direction.SouthEast => new Vector2(16, -15),
            Direction.SouthWest => new Vector2(-16, -15),
            Direction.NorthEast => new Vector2(16, 19),
            Direction.NorthWest => new Vector2(-16, 19),
            _ => Vector2.Zero
        };
        return (-frame.ToAngle()).RotateVec(tip / 32f) - Vector2.UnitY * 0.5f;
    }

    public EntityUid SpawnJeepFlash(EntityUid hull, NWVehicleTurretComponent turret, string prototype)
    {
        var visual = GetVisual(hull, turret);
        var frame = (_yaw[hull] + _eye.CurrentEye.Rotation).GetDir();
        var flash = SpawnAttachedTo(prototype, new EntityCoordinates(visual, JeepFlashOffset(frame)));
        _transform.SetLocalRotationNoLerp(flash, Angle.FromDegrees(-90));
        _jeepFlashes.Add(flash);
        return flash;
    }

    private void UpdateJeepFlashes()
    {
        for (var i = _jeepFlashes.Count - 1; i >= 0; i--)
        {
            var flash = _jeepFlashes[i];
            if (TerminatingOrDeleted(flash))
            {
                _jeepFlashes.RemoveAt(i);
                continue;
            }

            var visual = Transform(flash).ParentUid;
            if (TerminatingOrDeleted(visual)) continue;
            var frame = (_transform.GetWorldRotation(visual) + _eye.CurrentEye.Rotation).GetDir();
            _transform.SetLocalPositionNoLerp(flash, JeepFlashOffset(frame));
        }
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        SendAim();
        var query = EntityQueryEnumerator<NWVehicleTurretComponent>();
        while (query.MoveNext(out var uid, out var turret))
        {
            if (!TryComp<SpriteComponent>(uid, out var hullSprite)) continue;
            var visual = GetVisual(uid, turret);
            // Smooth packet arrivals over about 50 ms; never rotate the hull's sprite layers.
            var old = _yaw[uid];
            var difference = Math.Abs(Math.Atan2(Math.Sin(turret.WorldYaw.Theta - old.Theta),
                Math.Cos(turret.WorldYaw.Theta - old.Theta)));
            var rendered = NWVehicleTurretMath.Step(old, turret.WorldYaw,
                difference * (1 - Math.Exp(-20 * frameTime)));
            _yaw[uid] = rendered;
            var hullRotation = _transform.GetWorldRotation(uid);
            var eyeRotation = _eye.CurrentEye.Rotation;
            // RMC's Humvee sheets use a different roof anchor in each hull direction.
            // Keep the anchor tied to the hull, not to the independently rotating gun.
            var localAnchor = Vector2.Zero;
            if (turret.Visual.Id == "NWJeepMountVisual")
            {
                var pixels = GetRenderAlignedCardinalDir(hullRotation + eyeRotation) switch
                {
                    Direction.North => new Vector2(0,-8),
                    Direction.East => new Vector2(-20,18),
                    Direction.West => new Vector2(20,18),
                    _ => new Vector2(0,24)
                };
                localAnchor = (-(hullRotation + eyeRotation)).RotateVec(pixels / 32f);
            }
            if (turret.Visual.Id == "NWvehicleM60TurretVisual")
            {
                var facing = GetRenderAlignedCardinalDir(hullRotation + eyeRotation);
                var pixels = facing switch
                {
                    Direction.North => new Vector2(0, 4),
                    Direction.East => new Vector2(-6, 16),
                    Direction.West => new Vector2(6, 16),
                    _ => new Vector2(0, 15)
                };
                localAnchor = (-hullRotation).RotateVec((-eyeRotation).RotateVec(pixels / 32f));
            }
            _transform.SetLocalPositionNoLerp(visual, localAnchor);
            _transform.SetLocalRotationNoLerp(visual, rendered - hullRotation);
            if (!TryComp<SpriteComponent>(visual, out var sprite)) continue;
            _sprites.SetVisible((visual, sprite), hullSprite.Visible);
            if (!turret.TankBarrelOffset) continue;
            // RMC's LTB barrel sheet is separate from the turret and has directional anchors.
            var dir = (rendered + _eye.CurrentEye.Rotation).GetCardinalDir();
            var offset = dir switch
            {
                Direction.North => new Vector2(0, 30),
                Direction.East => new Vector2(30, 0),
                Direction.West => new Vector2(-30, 0),
                _ => new Vector2(0, -50)
            };
            sprite.LayerSetOffset(1, (-dir.ToAngle()).RotateVec(offset / 32f));
        }
        UpdateJeepFlashes();
    }

    // Match the four-direction sprite selection, including its diagonal boundary bias.
    // Derived from RMC VehicleTurretDirectionHelpers.
    private static Direction GetRenderAlignedCardinalDir(Angle facing)
    {
        var angle = facing.Reduced().FlipPositive();
        var mod = (Math.Floor(angle.Theta / MathHelper.PiOver2) % 2) - 0.5;
        var theta = angle.Theta + mod * -0.05;
        return ((int) Math.Round(theta / MathHelper.PiOver2) % 4) switch
        {
            0 => Direction.South,
            1 => Direction.East,
            2 => Direction.North,
            _ => Direction.West
        };
    }

    private void SendAim()
    {
        if (_timing.CurTime < _nextAim || _player.LocalEntity is not { } user ||
            !TryComp<CombatModeComponent>(user, out var combat) || !combat.IsInCombatMode ||
            !_guns.TryGetGun(user, out var gun, out _) || !HasComp<NWVehicleTurretComponent>(gun)) return;
        var mouse = _eye.PixelToMap(_input.MouseScreenPosition);
        if (mouse.MapId == MapId.Nullspace || mouse.MapId != Transform(gun).MapID) return;
        RaiseNetworkEvent(new NWVehicleAimRequest(GetNetEntity(gun), mouse.Position));
        _nextAim = _timing.CurTime + TimeSpan.FromSeconds(0.05);
    }

    public override void Shutdown()
    {
        foreach (var visual in _visuals.Values)
            if (Exists(visual)) QueueDel(visual);
        _jeepFlashes.Clear();
        _visuals.Clear();
        _yaw.Clear();
        _nextAim = TimeSpan.Zero;
        base.Shutdown();
    }
}
