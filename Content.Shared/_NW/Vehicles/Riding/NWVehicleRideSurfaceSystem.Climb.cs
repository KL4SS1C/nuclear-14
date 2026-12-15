// Adapted from RMC-14 VehicleRideSurface, Copyright (c) 2023-2026 RMC-14, MIT.
using System.Numerics;
using Content.Shared.DoAfter;
using Content.Shared.IdentityManagement;
using Content.Shared.Verbs;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.Shared._NW.Vehicles;

public sealed partial class NWVehicleRideSurfaceSystem
{
    private void OnGetAltVerbs(Entity<NWVehicleRideSurfaceComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanInteract || args.Using != null)
            return;

        if (!CanRide(args.Target, ent.Comp, args.User, Transform(args.Target).MapID, out _))
            return;

        if (TryComp(args.User, out NWVehicleRideSurfaceRiderComponent? rider) &&
            rider.Vehicle == args.Target)
        {
            var climbDownUser = args.User;
            var climbDownTarget = args.Target;
            var climbDownComp = ent.Comp;
            args.Verbs.Add(new AlternativeVerb
            {
                Act = () => TryStartClimbDownDoAfter(climbDownUser, climbDownTarget, climbDownComp),
                Text = Loc.GetString("nw-chassis-climb-down"),
            });
            return;
        }

        if (!CanClimbOnto(args.User, args.Target, ent.Comp, out _, out _, out _))
            return;

        var user = args.User;
        var target = args.Target;
        var comp = ent.Comp;
        args.Verbs.Add(new AlternativeVerb
        {
            Act = () => TryStartClimbDoAfter(user, target, comp),
            Text = Loc.GetString("nw-chassis-climb"),
        });
    }

    private void OnClimbDoAfterAttempt(
        Entity<NWVehicleRideSurfaceComponent> ent,
        ref DoAfterAttemptEvent<NWVehicleRideSurfaceClimbDoAfterEvent> args)
    {
        if (!CanClimbOnto(args.DoAfter.Args.User, ent.Owner, ent.Comp, out _, out _, out _))
            args.Cancel();
    }

    private void OnClimbDoAfter(Entity<NWVehicleRideSurfaceComponent> ent, ref NWVehicleRideSurfaceClimbDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        args.Handled = true;
        TryStartRiding(args.User, ent.Owner, ent.Comp);
    }

    private void OnClimbDownDoAfterAttempt(
        Entity<NWVehicleRideSurfaceComponent> ent,
        ref DoAfterAttemptEvent<NWVehicleRideSurfaceClimbDownDoAfterEvent> args)
    {
        if (!CanClimbDownFrom(args.DoAfter.Args.User, ent.Owner, ent.Comp))
            args.Cancel();
    }

    private void OnClimbDownDoAfter(Entity<NWVehicleRideSurfaceComponent> ent, ref NWVehicleRideSurfaceClimbDownDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
        {
            ClearClimbDownDoAfter(args.User, args.DoAfter.Id);
            return;
        }

        args.Handled = true;
        if (TryComp(args.User, out NWVehicleRideSurfaceRiderComponent? rider) &&
            rider.ClimbDownDoAfter == args.DoAfter.Id)
        {
            rider.ClimbDownCompleting = true;
        }

        if (TryStopRiding(args.User, ent.Owner, ent.Comp))
            return;

        ClearClimbDownDoAfter(args.User, args.DoAfter.Id);
    }

    private bool TryStartClimbDoAfter(EntityUid user, EntityUid vehicle, NWVehicleRideSurfaceComponent surface)
    {
        if (!CanClimbOnto(user, vehicle, surface, out _, out _, out _))
            return false;

        var climbDelay = surface.ClimbDelay;
        if (climbDelay <= TimeSpan.Zero)
            return TryStartRiding(user, vehicle, surface);

        var doAfter = new DoAfterArgs(
            EntityManager,
            user,
            climbDelay,
            new NWVehicleRideSurfaceClimbDoAfterEvent(),
            vehicle,
            target: vehicle)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            RequireCanInteract = false,
            DistanceThreshold = 3.2f,
            AttemptFrequency = AttemptFrequency.StartAndEnd,
            DuplicateCondition = DuplicateConditions.SameTarget | DuplicateConditions.SameEvent,
        };

        return _doAfter.TryStartDoAfter(doAfter);
    }

    private bool TryStartClimbDownDoAfter(
        EntityUid user,
        EntityUid vehicle,
        NWVehicleRideSurfaceComponent surface)
    {
        if (!CanClimbDownFrom(user, vehicle, surface))
            return false;

        if (!TryComp(user, out NWVehicleRideSurfaceRiderComponent? rider))
            return false;

        if (rider.ClimbDownCompleting)
            return true;

        if (TryGetRunningClimbDownDoAfter((user, rider), out _))
            return true;

        var climbDelay = surface.ClimbDownDelay;
        if (climbDelay <= TimeSpan.Zero)
            return TryStopRiding(user, vehicle, surface);

        var doAfter = new DoAfterArgs(
            EntityManager,
            user,
            climbDelay,
            new NWVehicleRideSurfaceClimbDownDoAfterEvent(),
            vehicle)
        {
            BreakOnMove = false, // Hull motion is not a cancellation. The rider and hull are rechecked on completion.
            BreakOnDamage = true,
            RequireCanInteract = false,
            AttemptFrequency = AttemptFrequency.StartAndEnd,
            DuplicateCondition = DuplicateConditions.SameTarget | DuplicateConditions.SameEvent,
            CancelDuplicate = false,
        };

        var started = _doAfter.TryStartDoAfter(doAfter, out var doAfterId);
        if (started)
        {
            rider.AutoExit = false;
            rider.ClimbDownDoAfter = doAfterId;
        }

        return started;
    }

    private bool TryStartRiding(EntityUid user, EntityUid vehicle, NWVehicleRideSurfaceComponent surface)
    {
        if (!CanClimbOnto(user, vehicle, surface, out var userXform, out var current, out var targetPosition))
            return false;

        var localPosition = WorldToLocal(targetPosition, current);
        _transform.SetMapCoordinates((user, userXform), new MapCoordinates(targetPosition, current.MapId));

        var rider = EnsureComp<NWVehicleRideSurfaceRiderComponent>(user);
        if (rider.Vehicle != vehicle)
            UntrackRider(user, rider.Vehicle);

        rider.Vehicle = vehicle;
        rider.LocalPosition = localPosition;
        rider.AutoExit = false;
        rider.ClimbDownDoAfter = null;
        rider.ClimbDownCompleting = false;
        Dirty(user, rider);
        TrackRider(vehicle, user);
        // Drop existing side contacts now that the rider ignores this hull.
        _physics.RegenerateContacts(user);

        var vehicleIdentity = Identity.Entity(vehicle, EntityManager);
        var selfMessage = Loc.GetString("nw-chassis-climb-self", ("vehicle", vehicleIdentity));
        var othersMessage = Loc.GetString(
            "nw-chassis-climb-others",
            ("user", Identity.Entity(user, EntityManager)),
            ("vehicle", vehicleIdentity));
        _popup.PopupPredicted(selfMessage, othersMessage, user, user);

        return true;
    }

    private bool TryStopRiding(EntityUid user, EntityUid vehicle, NWVehicleRideSurfaceComponent surface)
    {
        if (!CanClimbDownFrom(user, vehicle, surface))
            return false;

        var current = GetRideSurfaceTransform(Transform(vehicle));
        if (current.MapId != MapId.Nullspace &&
            _transformQuery.TryComp(user, out var userXform))
        {
            var userMap = _transform.GetMapCoordinates((user, userXform));
            var local = WorldToLocal(userMap.Position, current);
            if (!Contains(surface, local, surface.SoftBorderPadding))
                return false;

            Vector2 targetPosition;
            if (TryComp<NWVehicleRideSurfaceRiderComponent>(user, out var active) && active.AutoExit)
            {
                var edge = ExitDirection(user, surface, current, local);
                if (edge == Vector2.Zero || edge != active.ExitEdge ||
                    !TryGetClosestSurfaceLocal(surface, local, out var point))
                    return false;
                targetPosition = LocalToWorld(point + edge * (surface.SoftBorderPadding + ClimbDownExitOffset), current);
            }
            else if (!TryGetClimbDownPosition(surface, current, userMap.Position, out targetPosition))
                return false;

            if (!LandingClear(user, vehicle, current.MapId, targetPosition))
            {
                if (_net.IsServer)
                    _popup.PopupEntity(Loc.GetString("nw-chassis-blocked"), user, user);
                return false;
            }
            _transform.SetMapCoordinates((user, userXform), new MapCoordinates(targetPosition, current.MapId));
        }

        if (TryComp(user, out NWVehicleRideSurfaceRiderComponent? rider))
            ClearRider((user, rider), cancelDoAfter: false);
        else
            RemCompDeferred<NWVehicleRideSurfaceRiderComponent>(user);

        var vehicleIdentity = Identity.Entity(vehicle, EntityManager);
        var selfMessage = Loc.GetString("nw-chassis-climb-down-self", ("vehicle", vehicleIdentity));
        var othersMessage = Loc.GetString(
            "nw-chassis-climb-down-others",
            ("user", Identity.Entity(user, EntityManager)),
            ("vehicle", vehicleIdentity));
        _popup.PopupPredicted(selfMessage, othersMessage, user, user);

        return true;
    }

    private bool CanClimbOnto(
        EntityUid user,
        EntityUid vehicle,
        NWVehicleRideSurfaceComponent surface,
        out TransformComponent userXform,
        out RideSurfaceTransform current,
        out Vector2 targetPosition)
    {
        userXform = default!;
        current = default;
        targetPosition = default;

        if (HasComp<NWVehicleRideSurfaceRiderComponent>(user) ||
            !CanRide(vehicle, surface, user, Transform(vehicle).MapID, out userXform))
            return false;

        current = GetRideSurfaceTransform(Transform(vehicle));
        if (current.MapId == MapId.Nullspace)
            return false;

        var userMap = _transform.GetMapCoordinates((user, userXform));
        if (userMap.MapId != current.MapId)
            return false;

        var userLocal = WorldToLocal(userMap.Position, current);
        if (!CanStartClimbFrom(surface, userLocal))
            return false;

        if (!TryGetClimbOntoSurfacePoint(surface, current, userMap.Position, out targetPosition))
            return false;

        var climbRange = MathF.Max(0f, surface.ClimbRange);
        return (targetPosition - userMap.Position).LengthSquared() <= climbRange * climbRange;
    }

    private bool CanClimbDownFrom(EntityUid user, EntityUid vehicle, NWVehicleRideSurfaceComponent surface)
    {
        if (!TryComp(user, out NWVehicleRideSurfaceRiderComponent? rider) || rider.Vehicle != vehicle)
            return false;

        if (!CanRide(vehicle, surface, user, Transform(vehicle).MapID, out var userXform))
            return false;

        return TryGetValidRideSurface((user, rider), userXform, out _, out _);
    }

    private bool TryGetRunningClimbDownDoAfter(
        Entity<NWVehicleRideSurfaceRiderComponent> rider,
        out DoAfterId doAfterId)
    {
        doAfterId = default;
        if (rider.Comp.ClimbDownDoAfter is not { } active)
            return false;

        var status = _doAfter.GetStatus(active);
        if (status == DoAfterStatus.Running)
        {
            doAfterId = active;
            return true;
        }

        if (status == DoAfterStatus.Finished)
        {
            rider.Comp.ClimbDownCompleting = true;
            doAfterId = active;
            return true;
        }

        rider.Comp.ClimbDownDoAfter = null;
        rider.Comp.ClimbDownCompleting = false;
        return false;
    }

    private void ClearClimbDownDoAfter(EntityUid user, DoAfterId doAfterId)
    {
        if (!TryComp(user, out NWVehicleRideSurfaceRiderComponent? rider) ||
            rider.ClimbDownDoAfter != doAfterId)
        {
            return;
        }

        rider.AutoExit = false;
        rider.ClimbDownDoAfter = null;
        rider.ClimbDownCompleting = false;
    }
}
