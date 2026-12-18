using Robust.Client.Graphics;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Content.Shared.Buckle.Components;
using System.Numerics;
using Content.Shared._NW.Vehicles;
using Robust.Client.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;

namespace Content.Client._NW.Vehicles;

public sealed class NWJeepVisualSystem : EntitySystem
{
    [Dependency] private readonly SpriteSystem _sprites = default!;
    [Dependency] private readonly IEyeManager _eye = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly IPrototypeManager _protos = default!;
    [Dependency] private readonly Robust.Shared.Timing.IGameTiming _clock = default!;
    private const string Clip = "NWJeepSeatClip";
    private readonly Dictionary<EntityUid, EntityUid> _fronts = new();
    private readonly Dictionary<(EntityUid, int), (bool Open, TimeSpan End)> _animation = new();
    private readonly Dictionary<EntityUid, (Vector2 Offset, Angle Rotation, bool NoRot, bool Override, Direction Dir)> _saved = new();
    private readonly Dictionary<EntityUid, Vector2> _lines = new();
    private readonly HashSet<EntityUid> _seen = new();
    private static readonly string[] Doors = ["door_driver", "door_passenger", "tailgate"];
    private static readonly string[] Lamps =
        ["headlight_left_on", "headlight_right_on", "taillight_left_on", "taillight_right_on"];

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<BuckleComponent, BeforePostShaderRenderEvent>(OnRender);
        SubscribeLocalEvent<NWOpenVehicleComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnShutdown(Entity<NWOpenVehicleComponent> ent, ref ComponentShutdown args)
    {
        for (var i = 0; i < Doors.Length; i++) _animation.Remove((ent.Owner,i));
        if (_fronts.Remove(ent.Owner, out var overlay) && !TerminatingOrDeleted(overlay))
            QueueDel(overlay);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        _seen.Clear();
        var query = EntityQueryEnumerator<NWOpenVehicleComponent, NWVehicleComponent, PhysicsComponent>();
        while (query.MoveNext(out var uid, out var open, out var vehicle, out var body))
        {
            if (!_fronts.TryGetValue(uid, out var overlay) || TerminatingOrDeleted(overlay))
                _fronts[uid] = overlay = SpawnAttachedTo(HasComp<NWVehicleTurretComponent>(uid) ? "NWJeepGunnerForeground" : "NWJeepForeground", new EntityCoordinates(uid, Vector2.Zero));
            if (!TryComp<SpriteComponent>(overlay, out var sprite)) continue;
            var screen = _transform.GetWorldRotation(uid) + _eye.CurrentEye.Rotation;
            var dir = screen.GetCardinalDir();
            var residual = screen - dir.ToAngle();
            var slide = dir == Direction.North ? 0 : dir == Direction.South ? 1 : 16;
            _sprites.SetOffset((overlay, sprite), (sprite.NoRotation ? residual : sprite.SnapCardinals ? Angle.Zero : -dir.ToAngle()).RotateVec(new Vector2(0, slide / 32f)));
            if (TryComp<SpriteComponent>(uid, out var hull))
            {
                for (var i = 0; i < Doors.Length; i++)
                {
                    var raised = (open.Doors & (1 << i)) != 0;
                    if (!_animation.TryGetValue((uid,i), out var last))
                        _animation[(uid,i)] = last = (raised, TimeSpan.Zero);
                    if (last.Open != raised)
                        _animation[(uid,i)] = last = (raised, _clock.CurTime + TimeSpan.FromSeconds(.35));
                    var state = Doors[i] + (_clock.CurTime < last.End
                        ? raised ? "_opening" : "_closing"
                        : raised ? "_open" : "_closed");
                    if (hull.LayerMapTryGet(Doors[i], out var bottom))
                        hull.LayerSetState(bottom, state);
                    if (sprite.LayerMapTryGet(Doors[i], out var top))
                        sprite.LayerSetState(top, state + "_overlay");
                }
            }
            Place(uid, vehicle.Pilot, 0, dir, residual);
            Place(uid, open.Passenger, 1, dir, residual);
            Place(uid, vehicle.Gunner, 2, dir, residual);
            if (_sprites.TryGetLayer((overlay, sprite), 1, out var wheels, false))
            {
                var rolling = body.LinearVelocity.LengthSquared() > 0.01f;
                _sprites.LayerSetAutoAnimated(wheels, rolling);
                if (!rolling) sprite.LayerSetAnimationTime(1, 0f);
            }
            foreach (var key in Lamps)
                if (sprite.LayerMapTryGet(key, out var layer))
                    _sprites.LayerSetVisible((overlay, sprite), layer, vehicle.LightsEnabled);
        }
        var beds = EntityQueryEnumerator<NWPickupBedComponent, TransformComponent>();
        while (beds.MoveNext(out var truck, out _, out var transform))
        {
            var screen = _transform.GetWorldRotation(truck) + _eye.CurrentEye.Rotation;
            var direction = screen.GetCardinalDir();
            var children = transform.ChildEnumerator;
            while (children.MoveNext(out var passenger))
            {
                if (!TryComp<BuckleComponent>(passenger, out var buckle) || buckle.BuckledTo != truck ||
                    !TryComp<SpriteComponent>(passenger, out var sprite))
                    continue;

                PlaceInBed(truck, passenger, sprite, Transform(passenger).LocalPosition.X > 0,
                    direction, screen - direction.ToAngle());
            }
        }

        foreach (var id in _saved.Keys.ToArray())
        {
            if (_seen.Contains(id)) continue;
            if (TryComp<SpriteComponent>(id, out var spr))
            {
                var old = _saved[id];
                spr.NoRotation = old.NoRot;
                spr.EnableDirectionOverride = old.Override;
                spr.DirectionOverride = old.Dir;
                _sprites.SetRotation((id,spr), old.Rotation);
                _sprites.SetOffset((id,spr), old.Offset);
                _sprites.RemovePostShader(spr, Clip);
            }
            _saved.Remove(id);
            _lines.Remove(id);
        }
    }

    private void Place(EntityUid hull, EntityUid? who, int seat, Direction dir, Angle residual)
    {
        if (who is not { } id || !TryComp<SpriteComponent>(id, out var sprite) ||
            Transform(id).ParentUid != hull) return;
        var driver = seat == 0;
        var rear = seat == 2;
        var pixels = dir switch
        {
            Direction.North => rear ? new Vector2(0,-15) : new Vector2(driver ? -10 : 10,-3),
            Direction.East => rear ? new Vector2(-29,11) : new Vector2(-8,driver ? 6 : -8),
            Direction.West => rear ? new Vector2(29,11) : new Vector2(8,driver ? -8 : 6),
            _ => rear ? new Vector2(0,30) : new Vector2(driver ? 10 : -10,6)
        };
        var cut = dir == Direction.South ? 3 : dir == Direction.North ? 4 : 2;
        PlaceSprite(hull, id, sprite, dir, residual, pixels, rear ? null : pixels.Y - cut);
    }

    private void PlaceInBed(EntityUid hull, EntityUid id, SpriteComponent sprite, bool left,
        Direction direction, Angle residual)
    {
        // The bed is behind the cab. The near bench sits lower in profile.
        // Coordinates are pixels relative to the centre of each 96x96 pickup frame.
        var (x, y, lip, facing) = direction switch
        {
            Direction.East => left
                ? (-22, 5, -9, Direction.South)
                : (-34, -1, -9, Direction.North),
            Direction.West => left
                ? (34, -1, -9, Direction.North)
                : (22, 5, -9, Direction.South),
            // The animated pickup3 body is centered, unlike the pickup1 inventory icon.
            // Keep the two benches level. The cab roof obscures the lower body facing south.
            Direction.North => left
                ? (-14, -19, -30, Direction.East)
                : (14, -19, -30, Direction.West),
            _ => left
                ? (13, 29, 25, Direction.West)
                : (-13, 29, 25, Direction.East),
        };
        PlaceSprite(hull, id, sprite, facing, residual, new Vector2(x, y), lip);
    }

    private void PlaceSprite(EntityUid hull, EntityUid id, SpriteComponent sprite, Direction dir,
        Angle residual, Vector2 pixels, float? clipY)
    {
        _seen.Add(id);
        _saved.TryAdd(id, (sprite.Offset, sprite.Rotation, sprite.NoRotation, sprite.EnableDirectionOverride, sprite.DirectionOverride));
        sprite.NoRotation = true;
        sprite.EnableDirectionOverride = true;
        sprite.DirectionOverride = dir;
        _sprites.SetRotation((id,sprite), residual);
        var eye = _eye.CurrentEye.Rotation;
        var centre = _transform.GetWorldPosition(hull);
        var actual = eye.RotateVec(_transform.GetWorldPosition(id) - centre);
        _sprites.SetOffset((id,sprite), _saved[id].Offset + residual.RotateVec(pixels/32f) - actual);
        if (clipY == null)
        {
            if (_lines.Remove(id)) _sprites.RemovePostShader(sprite, Clip);
            return;
        }
        _lines[id] = centre + (-eye).RotateVec(_saved[id].Offset + residual.RotateVec(new Vector2(pixels.X, clipY.Value)/32f));
        if (!_sprites.TryGetPostShader(sprite, Clip, out _))
        {
            var shader = _protos.Index<ShaderPrototype>("NWJeepClip").InstanceUnique();
            _sprites.SetPostShader((id,sprite), new SpriteComponent.PostShaderArgs(Clip, shader)
            {
                RaiseShaderEvent = true
            });
        }
    }

    private void OnRender(Entity<BuckleComponent> ent, ref BeforePostShaderRenderEvent args)
    {
        if (args.Id != Clip || !_lines.TryGetValue(ent.Owner, out var world)) return;
        var pt = args.Viewport.WorldToLocal(world) / args.Viewport.Size;
        args.Shader.SetParameter("line_origin", new Vector2(pt.X, 1 - pt.Y));
        args.Shader.SetParameter("line_normal", Vector2.UnitY);
        args.Shader.SetParameter("clip_enabled", true);
    }
}
