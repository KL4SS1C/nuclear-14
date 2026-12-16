// Adapted from RMC-14 VehicleRideSurface, Copyright (c) 2023-2026 RMC-14, MIT.
using System.Numerics;
using System.Linq;
using Content.Shared.Physics;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Content.Shared.Buckle.Components;
using Content.Shared.DoAfter;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Stunnable;
using Content.Shared.Verbs;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Network;
using Robust.Shared.Physics.Events;
using Robust.Shared.Player;
using Robust.Shared.Physics.Systems;

namespace Content.Shared._NW.Vehicles;

public sealed partial class NWVehicleRideSurfaceSystem : EntitySystem
{
    private const float TransformPositionEpsilon = 0.000001f;
    private const float TransformRotationEpsilon = 0.0001f;
    private const float ClimbDownExitOffset = 0.1f;
    private const float ClimbOntoSurfaceInset = 0.45f;
    private const float RiderLocalPositionEpsilon = 0.0001f;

    [Dependency] private readonly SharedDoAfterSystem _doAfter = default!;
    [Dependency] private readonly INetManager _net = default!;
    [Dependency] private readonly ISharedPlayerManager _player = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly SharedStunSystem _stun = default!;
    [Dependency] private readonly SharedPhysicsSystem _physics = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;

    private readonly Dictionary<EntityUid, RideSurfaceTransform> _lastTransforms = new();
    private readonly Dictionary<EntityUid, HashSet<EntityUid>> _ridersByVehicle = new();
    private readonly HashSet<EntityUid> _justMounted = new();
    private readonly HashSet<EntityUid> _movedRiders = new();
    private readonly List<EntityUid> _riderBuffer = new();

    private EntityQuery<BuckleComponent> _buckleQuery;
    private EntityQuery<MobStateComponent> _mobStateQuery;
    private EntityQuery<TransformComponent> _transformQuery;

    public override void Initialize()
    {
        base.Initialize();

        _buckleQuery = GetEntityQuery<BuckleComponent>();
        _mobStateQuery = GetEntityQuery<MobStateComponent>();
        _transformQuery = GetEntityQuery<TransformComponent>();

        SubscribeLocalEvent<NWVehicleRideSurfaceComponent, ComponentShutdown>(OnRideSurfaceShutdown);
        SubscribeLocalEvent<NWVehicleRideSurfaceComponent, GetVerbsEvent<AlternativeVerb>>(OnGetAltVerbs);
        SubscribeLocalEvent<NWVehicleRideSurfaceComponent, DoAfterAttemptEvent<NWVehicleRideSurfaceClimbDoAfterEvent>>(OnClimbDoAfterAttempt);
        SubscribeLocalEvent<NWVehicleRideSurfaceComponent, NWVehicleRideSurfaceClimbDoAfterEvent>(OnClimbDoAfter);
        SubscribeLocalEvent<NWVehicleRideSurfaceComponent, DoAfterAttemptEvent<NWVehicleRideSurfaceClimbDownDoAfterEvent>>(OnClimbDownDoAfterAttempt);
        SubscribeLocalEvent<NWVehicleRideSurfaceComponent, NWVehicleRideSurfaceClimbDownDoAfterEvent>(OnClimbDownDoAfter);
        SubscribeLocalEvent<NWVehicleRideSurfaceRiderComponent, PreventCollideEvent>(OnRiderPreventCollide);
        SubscribeLocalEvent<NWVehicleRideSurfaceRiderComponent, AfterAutoHandleStateEvent>(OnRiderState);
        SubscribeLocalEvent<NWVehicleRideSurfaceRiderComponent, ComponentShutdown>(OnRiderShutdown);
    }

    [Dependency] private readonly EntityLookupSystem _lookup = default!;

    private bool LandingClear(EntityUid user, EntityUid hull, MapId map, Vector2 target)
    {
        var half = new Vector2(0.35f);
        foreach (var other in _lookup.GetEntitiesIntersecting(map, new Box2(target - half, target + half)))
        {
            if (other == hull || other == user || HasComp<MapGridComponent>(other) ||
                !TryComp<PhysicsComponent>(other, out var body) || !body.CanCollide ||
                !TryComp<FixturesComponent>(other, out var fixtures))
                continue;
            if (fixtures.Fixtures.Values.Any(f => f.Hard && (f.CollisionLayer & (int) CollisionGroup.MobMask) != 0))
                return false;
        }
        return true;
    }

    private void OnRiderPreventCollide(Entity<NWVehicleRideSurfaceRiderComponent> ent, ref PreventCollideEvent args)
    {
        if (ent.Comp.Vehicle == args.OtherEntity)
            args.Cancelled = true;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        _movedRiders.Clear();

        var query = EntityQueryEnumerator<NWVehicleRideSurfaceComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var surface, out var xform))
        {
            var current = GetRideSurfaceTransform(xform);
            if (surface.Bounds.Count == 0 || current.MapId == MapId.Nullspace)
            {
                ClearSurface(uid);
                continue;
            }

            if (!_lastTransforms.TryGetValue(uid, out var previous) || previous.MapId != current.MapId)
            {
                _lastTransforms[uid] = current;
                continue;
            }

            if (IsSameTransform(previous, current))
                continue;

            CarryRiders(uid, surface, previous, current);
            _lastTransforms[uid] = current;
        }

        _justMounted.Clear();
        // Clients predict walking and carry, never detach on a transient snapshot.
        if (_net.IsServer)
            ValidateRiders();
    }

    private void OnRideSurfaceShutdown(Entity<NWVehicleRideSurfaceComponent> ent, ref ComponentShutdown args)
    {
        ClearSurface(ent.Owner);
    }

    // Restoring a network snapshot does not replay the climb action.
    private void OnRiderState(Entity<NWVehicleRideSurfaceRiderComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (_net.IsClient && ent.Owner == _player.LocalEntity && ent.Comp.Vehicle.IsValid())
        {
            if (!_ridersByVehicle.TryGetValue(ent.Comp.Vehicle, out var riders) || !riders.Contains(ent.Owner))
            {
                TrackRider(ent.Comp.Vehicle, ent.Owner);
                _justMounted.Add(ent.Owner);
                if (HasComp<PhysicsComponent>(ent.Owner))
                    _physics.RegenerateContacts(ent.Owner);
            }
        }
    }

    private void OnRiderShutdown(Entity<NWVehicleRideSurfaceRiderComponent> ent, ref ComponentShutdown args)
    {
        UntrackRider(ent.Owner, ent.Comp.Vehicle);
    }

    private void ClearSurface(EntityUid uid)
    {
        _lastTransforms.Remove(uid);

        if (_net.IsClient || !_ridersByVehicle.TryGetValue(uid, out var riders))
            return;

        _riderBuffer.Clear();
        _riderBuffer.AddRange(riders);
        foreach (var rider in _riderBuffer)
        {
            if (TryComp(rider, out NWVehicleRideSurfaceRiderComponent? riderComp))
                ClearRider((rider, riderComp));
            else
                RemCompDeferred<NWVehicleRideSurfaceRiderComponent>(rider);
        }

        _riderBuffer.Clear();
        _ridersByVehicle.Remove(uid);
    }

    private void TrackRider(EntityUid vehicle, EntityUid rider)
    {
        if (!_ridersByVehicle.TryGetValue(vehicle, out var riders))
            _ridersByVehicle[vehicle] = riders = new HashSet<EntityUid>();

        riders.Add(rider);
    }

    private void UntrackRider(EntityUid rider, EntityUid vehicle)
    {
        if (!vehicle.IsValid() || !_ridersByVehicle.TryGetValue(vehicle, out var riders))
            return;

        riders.Remove(rider);
        if (riders.Count == 0)
            _ridersByVehicle.Remove(vehicle);
    }

    private RideSurfaceTransform GetRideSurfaceTransform(TransformComponent xform)
    {
        var (position, rotation) = _transform.GetWorldPositionRotation(xform, _transformQuery);
        return new RideSurfaceTransform(xform.MapID, position, rotation);
    }

    private static bool Contains(NWVehicleRideSurfaceComponent surface, Vector2 localPoint, float padding)
    {
        padding = MathF.Max(0f, padding);
        foreach (var bounds in surface.Bounds)
        {
            if (bounds.IsValid() && bounds.Enlarged(padding).Contains(localPoint))
                return true;
        }

        return false;
    }

    private static bool CanStartClimbFrom(NWVehicleRideSurfaceComponent surface, Vector2 localPoint)
    {
        if (surface.ClimbBounds.Count == 0)
            return Contains(surface, localPoint, MathF.Max(0f, surface.ClimbRange));

        foreach (var bounds in surface.ClimbBounds)
        {
            if (bounds.IsValid() && bounds.Contains(localPoint))
                return true;
        }

        return false;
    }

    private static bool TryGetClosestSurfaceLocal(
        NWVehicleRideSurfaceComponent surface,
        Vector2 localPoint,
        out Vector2 closestLocal)
    {
        return TryGetClosestSurfaceLocal(surface, localPoint, out closestLocal, out _);
    }

    private static bool TryGetClosestSurfaceLocal(
        NWVehicleRideSurfaceComponent surface,
        Vector2 localPoint,
        out Vector2 closestLocal,
        out Box2 closestBounds)
    {
        closestLocal = default;
        closestBounds = default;
        var closestDistance = float.MaxValue;
        var found = false;

        foreach (var bounds in surface.Bounds)
        {
            if (!bounds.IsValid())
                continue;

            var clamped = new Vector2(
                Math.Clamp(localPoint.X, bounds.Left, bounds.Right),
                Math.Clamp(localPoint.Y, bounds.Bottom, bounds.Top));
            var distance = (clamped - localPoint).LengthSquared();
            if (distance >= closestDistance)
                continue;

            closestDistance = distance;
            closestLocal = clamped;
            closestBounds = bounds;
            found = true;
        }

        return found;
    }

    private static bool TryGetClimbOntoSurfacePoint(
        NWVehicleRideSurfaceComponent surface,
        RideSurfaceTransform transform,
        Vector2 worldPoint,
        out Vector2 targetPosition)
    {
        targetPosition = default;
        var localPoint = WorldToLocal(worldPoint, transform);
        if (!TryGetClosestSurfaceLocal(surface, localPoint, out var closestLocal, out var closestBounds))
            return false;

        targetPosition = LocalToWorld(InsetIntoSurface(closestLocal, closestBounds), transform);
        return true;
    }

    private static Vector2 InsetIntoSurface(Vector2 localPoint, Box2 bounds)
    {
        var toCenter = bounds.Center - localPoint;
        var distance = toCenter.Length();
        if (distance <= 0.0001f)
            return localPoint;

        var target = localPoint + toCenter / distance * MathF.Min(ClimbOntoSurfaceInset, distance);
        return new Vector2(
            Math.Clamp(target.X, bounds.Left, bounds.Right),
            Math.Clamp(target.Y, bounds.Bottom, bounds.Top));
    }

    private static bool TryGetClimbDownPosition(
        NWVehicleRideSurfaceComponent surface,
        RideSurfaceTransform transform,
        Vector2 worldPoint,
        out Vector2 targetPosition)
    {
        targetPosition = worldPoint;
        var localPoint = WorldToLocal(worldPoint, transform);
        var closestDistance = float.MaxValue;
        var found = false;

        foreach (var bounds in surface.Bounds)
        {
            if (!bounds.IsValid())
                continue;

            var clamped = new Vector2(
                Math.Clamp(localPoint.X, bounds.Left, bounds.Right),
                Math.Clamp(localPoint.Y, bounds.Bottom, bounds.Top));

            var leftDistance = MathF.Abs(clamped.X - bounds.Left);
            var rightDistance = MathF.Abs(bounds.Right - clamped.X);
            var bottomDistance = MathF.Abs(clamped.Y - bounds.Bottom);
            var topDistance = MathF.Abs(bounds.Top - clamped.Y);

            var distance = Math.Min(Math.Min(leftDistance, rightDistance), Math.Min(bottomDistance, topDistance));
            if (distance >= closestDistance)
                continue;

            closestDistance = distance;
            found = true;

            var softBorderPadding = MathF.Max(0f, surface.SoftBorderPadding) + ClimbDownExitOffset;
            if (distance == leftDistance)
                clamped.X = bounds.Left - softBorderPadding;
            else if (distance == rightDistance)
                clamped.X = bounds.Right + softBorderPadding;
            else if (distance == bottomDistance)
                clamped.Y = bounds.Bottom - softBorderPadding;
            else
                clamped.Y = bounds.Top + softBorderPadding;

            targetPosition = LocalToWorld(clamped, transform);
        }

        return found;
    }

    private static Vector2 WorldToLocal(Vector2 world, RideSurfaceTransform transform)
    {
        return (-transform.Rotation).RotateVec(world - transform.Position);
    }

    private static Vector2 LocalToWorld(Vector2 local, RideSurfaceTransform transform)
    {
        return transform.Position + transform.Rotation.RotateVec(local);
    }

    private static bool IsSameTransform(RideSurfaceTransform previous, RideSurfaceTransform current)
    {
        return (current.Position - previous.Position).LengthSquared() <= TransformPositionEpsilon &&
               MathF.Abs((float) (current.Rotation - previous.Rotation).Theta) <= TransformRotationEpsilon;
    }

    private readonly record struct RideSurfaceTransform(MapId MapId, Vector2 Position, Angle Rotation);
}
