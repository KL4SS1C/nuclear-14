// Adapted from RMC-14 VehicleRideSurface, Copyright (c) 2023-2026 RMC-14, MIT.
using System.Numerics;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.CCVar;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.Shared._NW.Vehicles;

public sealed partial class NWVehicleRideSurfaceSystem
{
    [Dependency] private readonly SharedMoverController _mover = default!;
    [Dependency] private readonly IGameTiming _clock = default!;
    [Dependency] private readonly IConfigurationManager _config = default!;

    // Use movement keys in hull coordinates. Vehicle motion alone must never start a dismount.
    private Vector2 ExitDirection(EntityUid uid, NWVehicleRideSurfaceComponent surface,
        RideSurfaceTransform current, Vector2 local)
    {
        if (!TryComp<InputMoverComponent>(uid, out var input) ||
            !TryGetClosestSurfaceLocal(surface, local, out _, out var box))
            return Vector2.Zero;
        var (walk, sprint) = _mover.GetVelocityInput(input);
        var world = walk + sprint;
        if (_config.GetCVar(CCVars.RelativeMovement))
            world = _mover.GetParentGridAngle(input).RotateVec(world);
        var direction = (-current.Rotation).RotateVec(world);
        const float epsilon = 0.025f;
        if (local.X >= box.Right - epsilon && direction.X > 0.4f) return Vector2.UnitX;
        if (local.X <= box.Left + epsilon && direction.X < -0.4f) return -Vector2.UnitX;
        if (local.Y >= box.Top - epsilon && direction.Y > 0.4f) return Vector2.UnitY;
        if (local.Y <= box.Bottom + epsilon && direction.Y < -0.4f) return -Vector2.UnitY;
        return Vector2.Zero;
    }

    private void UpdateAutoExit(EntityUid uid, NWVehicleRideSurfaceRiderComponent rider,
        NWVehicleRideSurfaceComponent surface, RideSurfaceTransform current, Vector2 local)
    {
        var edge = ExitDirection(uid, surface, current, local);
        if (edge != rider.ExitEdge)
        {
            if (rider.AutoExit && rider.ClimbDownDoAfter is { } active)
                _doAfter.Cancel(active);
            rider.ExitEdge = edge;
            rider.WaitForRelease = false;
            rider.ExitAt = _clock.CurTime + TimeSpan.FromSeconds(0.35);
        }

        if (edge == Vector2.Zero || rider.WaitForRelease || rider.ClimbDownDoAfter != null ||
            rider.ExitAt is not { } at || _clock.CurTime < at)
            return;

        rider.WaitForRelease = true;
        if (TryStartClimbDownDoAfter(uid, rider.Vehicle, surface) && rider.ClimbDownDoAfter != null)
            rider.AutoExit = true;
    }

    private void CarryRiders(
        EntityUid vehicle,
        NWVehicleRideSurfaceComponent surface,
        RideSurfaceTransform previous,
        RideSurfaceTransform current)
    {
        if (!_ridersByVehicle.TryGetValue(vehicle, out var riders))
            return;

        _riderBuffer.Clear();
        _riderBuffer.AddRange(riders);

        foreach (var rider in _riderBuffer)
        {
            if (_net.IsClient && rider != _player.LocalEntity)
                continue;

            if (!TryComp(rider, out NWVehicleRideSurfaceRiderComponent? riderComp) ||
                riderComp.Vehicle != vehicle ||
                !_transformQuery.TryComp(rider, out var riderXform))
            {
                UntrackRider(rider, vehicle);
                continue;
            }

            TryCarryRider(vehicle, surface, previous, current, (rider, riderComp), riderXform);
        }

        _riderBuffer.Clear();
    }

    private bool TryCarryRider(
        EntityUid vehicle,
        NWVehicleRideSurfaceComponent surface,
        RideSurfaceTransform previous,
        RideSurfaceTransform current,
        Entity<NWVehicleRideSurfaceRiderComponent> rider,
        TransformComponent riderXform)
    {
        if (_movedRiders.Contains(rider.Owner))
            return false;

        if (!CanRide(vehicle, surface, rider.Owner, current.MapId, out _))
            return false;

        var riderMap = _transform.GetMapCoordinates((rider.Owner, riderXform));
        // A turn moves a corner much further than the hull centre. Only guard
        // against teleporting the hull, not the displacement caused by rotation.
        var limit = MathF.Max(0f, surface.MaxCarryDistance);
        if ((current.Position - previous.Position).LengthSquared() > limit * limit)
            return false;

        var targetLocal = WorldToLocal(riderMap.Position, previous);
        if (!Contains(surface, targetLocal, surface.SoftBorderPadding))
            return false;

        var targetPosition = LocalToWorld(targetLocal, current);
        var delta = targetPosition - riderMap.Position;
        if (delta.LengthSquared() > 0.000001f)
            _transform.SetMapCoordinates((rider.Owner, riderXform), new MapCoordinates(targetPosition, current.MapId));

        SetRiderLocalPosition(rider, targetLocal);

        _movedRiders.Add(rider.Owner);
        return true;
    }

    private void ValidateRiders()
    {
        _riderBuffer.Clear();
        foreach (var riders in _ridersByVehicle.Values)
            _riderBuffer.AddRange(riders);

        foreach (var uid in _riderBuffer)
        {
            if (!TryComp(uid, out NWVehicleRideSurfaceRiderComponent? rider) ||
                !_transformQuery.TryComp(uid, out var riderXform))
            {
                if (rider != null)
                    UntrackRider(uid, rider.Vehicle);

                continue;
            }

            if (rider.ClimbDownCompleting)
                continue;

            if (_net.IsClient && uid != _player.LocalEntity)
                continue;

            if (!TryGetValidRideSurface((uid, rider), riderXform, out var surface, out var current))
            {
                ClearRider((uid, rider));
                continue;
            }

            var riderMap = _transform.GetMapCoordinates((uid, riderXform));
            var local = WorldToLocal(riderMap.Position, current);
            // Hold the rider on the deck while the exit action is pending.
            // A large external displacement can still knock the rider off.
            if (!Contains(surface, local, 0f))
            {
                if (!Contains(surface, local, surface.SoftBorderPadding) ||
                    !TryGetClosestSurfaceLocal(surface, local, out var edge))
                {
                    FallOffSurface((uid, rider), surface);
                    continue;
                }

                local = edge;
                _transform.SetMapCoordinates((uid, riderXform),
                    new MapCoordinates(LocalToWorld(local, current), current.MapId));
            }

            SetRiderLocalPosition((uid, rider), local);
            if (_net.IsServer)
                UpdateAutoExit(uid, rider, surface, current, local);
        }

        _riderBuffer.Clear();
    }

    private void FallOffSurface(
        Entity<NWVehicleRideSurfaceRiderComponent> rider,
        NWVehicleRideSurfaceComponent surface)
    {
        if (_net.IsServer)
        {
            if (surface.FallOffKnockdown > TimeSpan.Zero)
                _stun.TryKnockdown(rider.Owner, surface.FallOffKnockdown, true);

            if (surface.FallOffStun > TimeSpan.Zero)
                _stun.TryStun(rider.Owner, surface.FallOffStun, true);
        }

        ClearRider(rider);
    }

    private void ClearRider(Entity<NWVehicleRideSurfaceRiderComponent> rider, bool cancelDoAfter = true)
    {
        if (cancelDoAfter && rider.Comp.ClimbDownDoAfter is { } doAfter)
            _doAfter.Cancel(doAfter);

        UntrackRider(rider.Owner, rider.Comp.Vehicle);

        rider.Comp.Vehicle = EntityUid.Invalid;
        rider.Comp.ClimbDownDoAfter = null;
        rider.Comp.ClimbDownCompleting = false;
        Dirty(rider);
        RemCompDeferred<NWVehicleRideSurfaceRiderComponent>(rider);
    }

    private void SetRiderLocalPosition(Entity<NWVehicleRideSurfaceRiderComponent> rider, System.Numerics.Vector2 local)
    {
        if (_net.IsClient)
            return;

        if ((rider.Comp.LocalPosition - local).LengthSquared() <= RiderLocalPositionEpsilon)
            return;

        rider.Comp.LocalPosition = local;
        Dirty(rider);
    }

    private bool TryGetValidRideSurface(
        Entity<NWVehicleRideSurfaceRiderComponent> rider,
        TransformComponent riderXform,
        out NWVehicleRideSurfaceComponent surface,
        out RideSurfaceTransform current)
    {
        surface = default!;
        current = default;

        var vehicle = rider.Comp.Vehicle;
        if (!vehicle.IsValid() || TerminatingOrDeleted(vehicle))
            return false;

        if (!TryComp<NWVehicleRideSurfaceComponent>(vehicle, out var surfaceComp) || !_transformQuery.HasComp(vehicle))
            return false;

        surface = surfaceComp;
        current = GetRideSurfaceTransform(_transformQuery.Comp(vehicle));
        if (current.MapId == MapId.Nullspace || riderXform.MapID != current.MapId)
            return false;

        if (!CanRide(vehicle, surface, rider.Owner, current.MapId, out _))
            return false;

        return true;
    }

    private bool CanRide(
        EntityUid vehicle,
        NWVehicleRideSurfaceComponent surface,
        EntityUid rider,
        MapId mapId,
        out TransformComponent riderXform)
    {
        riderXform = default!;

        if (rider == vehicle || TerminatingOrDeleted(rider))
            return false;

        if (_net.IsClient && rider != _player.LocalEntity)
            return false;

        if (!_mobStateQuery.HasComp(rider))
            return false;

        if (!_transformQuery.HasComp(rider))
            return false;

        riderXform = _transformQuery.Comp(rider);

        if (riderXform.MapID != mapId || riderXform.Anchored)
            return false;

        if (!surface.CarryBuckled &&
            _buckleQuery.TryComp(rider, out var buckle) &&
            buckle.Buckled)
        {
            return false;
        }

        return true;
    }
}
