using System.Numerics;
using Robust.Shared.Map;

namespace Content.Shared._NW.Vehicles;

public sealed partial class NWVehicleRideSurfaceSystem
{
    public void CollectBlastRiders(EntityUid vehicle, HashSet<EntityUid> affected)
    {
        if (_net.IsServer && _ridersByVehicle.TryGetValue(vehicle, out var riders))
            affected.UnionWith(riders);
    }

    /// <summary>Force an exterior fall without a voluntary climb-down delay.</summary>
    public bool TryBlastFall(EntityUid user)
    {
        if (!_net.IsServer || TerminatingOrDeleted(user) ||
            !TryComp<NWVehicleRideSurfaceRiderComponent>(user, out var rider) ||
            !TryComp<NWVehicleRideSurfaceComponent>(rider.Vehicle, out var surface))
            return false;

        var hull = rider.Vehicle;
        var current = GetRideSurfaceTransform(Transform(hull));
        var xform = Transform(user);
        if (current.MapId == MapId.Nullspace || xform.MapID != current.MapId)
            return false;

        var local = WorldToLocal(_transform.GetWorldPosition(user), current);
        var margin = MathF.Max(0.6f, surface.SoftBorderPadding + ClimbDownExitOffset);
        var best = float.MaxValue;
        var target = Vector2.Zero;
        foreach (var box in surface.Bounds)
        {
            if (!box.IsValid()) continue;
            var x = Math.Clamp(local.X, box.Left, box.Right);
            var y = Math.Clamp(local.Y, box.Bottom, box.Top);
            Check(new Vector2(box.Left - margin, y));
            Check(new Vector2(box.Right + margin, y));
            Check(new Vector2(x, box.Bottom - margin));
            Check(new Vector2(x, box.Top + margin));
        }

        // Do not place a character inside a wall when every exit is blocked.
        if (best == float.MaxValue)
        {
            if (surface.FallOffKnockdown > TimeSpan.Zero)
                _stun.TryKnockdown(user, surface.FallOffKnockdown, true);
            return false;
        }

        _transform.SetMapCoordinates((user, xform), new MapCoordinates(target, current.MapId));
        FallOffSurface((user, rider), surface);
        return true;

        void Check(Vector2 candidate)
        {
            var distance = Vector2.DistanceSquared(local, candidate);
            if (distance >= best || Contains(surface, candidate, 0.35f)) return;
            var world = LocalToWorld(candidate, current);
            if (!LandingClear(user, hull, current.MapId, world)) return;
            best = distance;
            target = world;
        }
    }
}
