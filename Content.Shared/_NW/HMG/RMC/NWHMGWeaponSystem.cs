using Robust.Shared.Map;
using Robust.Shared.Timing;
using Content.Shared.CombatMode;
using Content.Shared.Mobs.Systems;
using Content.Shared.Buckle.Components;
using Content.Shared.Foldable;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Hands.Components;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;

namespace Content.Shared._NW.HMG.RMC;

// Port of RMC MountableWeaponSystem: the mount controls the contained gun, not a gun in the user's hands.
public sealed class NWHMGWeaponSystem : EntitySystem
{
    [Dependency] private readonly SharedHandsSystem _hands = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly SharedNWHMGMountSystem _mounts = default!;

    [Dependency] private readonly SharedCombatModeSystem _combat = default!;
    [Dependency] private readonly MobStateSystem _mobs = default!;
    [Dependency] private readonly IGameTiming _timing = default!;

    public bool TryAim(EntityUid user, EntityUid gun, MapCoordinates target)
    {
        if (!_combat.IsInCombatMode(user) || _mobs.IsIncapacitated(user) ||
            !TryComp<NWHMGWeaponComponent>(gun, out var weapon) || weapon.MountedTo is not {} netMount)
            return false;
        var uid = GetEntity(netMount);
        if (!TryComp<NWHMGMountComponent>(uid, out var mount) || mount.User != user ||
            mount.MountedEntity != gun || mount.Broken || !mount.IsWeaponSecured || mount.FixedNest ||
            !Transform(uid).Anchored || TryComp<FoldableComponent>(uid, out var fold) && fold.IsFolded ||
            !TryComp<BuckleComponent>(user, out var buckle) || buckle.BuckledTo != uid ||
            !TryComp<HandsComponent>(user, out var hands) || hands.CountFreeHands() < weapon.RequiredFreeHands ||
            _timing.CurTime < weapon.NextAim)
            return false;
        var origin = _transform.GetMapCoordinates(uid);
        var delta = target.Position - origin.Position;
        if (target.MapId != origin.MapId || !float.IsFinite(delta.X) || !float.IsFinite(delta.Y) ||
            delta.LengthSquared() < 0.0001f || delta.LengthSquared() > 128 * 128)
            return false;
        weapon.NextAim = _timing.CurTime + TimeSpan.FromSeconds(0.04);
        var facing = delta.ToWorldAngle().GetCardinalDir();
        if (facing == _transform.GetWorldRotation(uid).GetCardinalDir()) return true;
        var behind = _transform.GetMoverCoordinates(uid).Offset(facing.GetOpposite().ToIntVec());
        if (_mounts.IsBlocked(behind, CollisionGroup.Impassable)) return false;
        // The RSI has four directional frames. Rotate the whole assembly, including its strap.
        _transform.SetWorldRotation(uid, facing.ToAngle());
        return true;
    }

    public EntityCoordinates GetMuzzleCoordinates(EntityUid gun)
    {
        if (!TryComp<NWHMGWeaponComponent>(gun, out var weapon) || weapon.MountedTo is not {} netMount)
            return Transform(gun).Coordinates;
        var mount = GetEntity(netMount);
        var origin = _transform.GetMapCoordinates(mount);
        return _transform.ToCoordinates(new MapCoordinates(origin.Position +
            _transform.GetWorldRotation(mount).ToWorldVec() * 0.45f, origin.MapId));
    }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<NWHMGWeaponComponent, ShotAttemptedEvent>(OnShot);
        SubscribeLocalEvent<NWHMGWeaponComponent, NWHMGOverheatedEvent>(OnOverheated);
        SubscribeLocalEvent<NWHMGWeaponComponent, NWHMGHeatGainedEvent>(OnHeat);
        SubscribeLocalEvent<NWHMGWeaponComponent, GunShotEvent>(OnFired);
    }

    private void OnShot(Entity<NWHMGWeaponComponent> ent, ref ShotAttemptedEvent args)
    {
        if (ent.Comp.MountedTo is not { } netMount || args.Used.Comp.ShootCoordinates is not { } target)
        {
            args.Cancel();
            return;
        }
        var uid = GetEntity(netMount);
        if (!TryComp<NWHMGMountComponent>(uid, out var mount) || mount.User != args.User ||
            mount.MountedEntity != ent.Owner || mount.Broken || !mount.IsWeaponSecured ||
            !Transform(uid).Anchored || TryComp<FoldableComponent>(uid, out var fold) && fold.IsFolded ||
            !TryComp<BuckleComponent>(args.User, out var buckle) || buckle.BuckledTo != uid)
        {
            args.Cancel();
            return;
        }
        var origin = _transform.GetMapCoordinates(uid);
        var destination = _transform.ToMapCoordinates(target);
        var delta = destination.Position - origin.Position;
        if (origin.MapId != destination.MapId || !float.IsFinite(delta.X) || !float.IsFinite(delta.Y) || delta.LengthSquared() < 0.0001f)
        {
            args.Cancel();
            return;
        }
        var targetAngle = delta.ToWorldAngle();
        var front = _transform.GetWorldRotation(uid);
        if (Math.Abs(Angle.ShortestDistance(front, targetAngle).Degrees) > ent.Comp.ShootArc / 2f)
        {
            args.Cancel();
            var facing = targetAngle.GetCardinalDir();
            var behind = _transform.GetMoverCoordinates(uid).Offset(facing.GetOpposite().ToIntVec());
            if (_mounts.IsBlocked(behind, CollisionGroup.Impassable))
            {
                _popup.PopupClient(Loc.GetString("emplacement-mount-rotate-fail"), args.User, args.User);
                return;
            }
            if (mount.CanRotateWithoutTool)
            {
                var diff = (int)facing - (int)front.GetCardinalDir();
                if (diff > 4) diff -= 8;
                else if (diff < -4) diff += 8;
                _mounts.RotateMount((uid, mount), args.User, diff * 45);
            }
            return;
        }
        if (!TryComp<HandsComponent>(args.User, out var hands) || hands.CountFreeHands() < ent.Comp.RequiredFreeHands)
        {
            args.Cancel();
            _popup.PopupClient(Loc.GetString("mountable-weapon-no-free-hands"), args.User, args.User);
        }
    }

    private void OnFired(Entity<NWHMGWeaponComponent> ent, ref GunShotEvent args)
    {
        if (ent.Comp.MountedTo is { } mount) _mounts.UpdateAppearance(GetEntity(mount));
    }

    private void OnOverheated(Entity<NWHMGWeaponComponent> ent, ref NWHMGOverheatedEvent args)
    {
        if (ent.Comp.MountedTo is not { } mount) return;
        var ev = new NWHMGRelayedEvent<NWHMGOverheatedEvent>(args);
        RaiseLocalEvent(GetEntity(mount), ref ev);
    }

    private void OnHeat(Entity<NWHMGWeaponComponent> ent, ref NWHMGHeatGainedEvent args)
    {
        if (ent.Comp.MountedTo is not { } mount) return;
        var ev = new NWHMGRelayedEvent<NWHMGHeatGainedEvent>(args);
        RaiseLocalEvent(GetEntity(mount), ref ev);
    }
}

[ByRefEvent]
public record struct NWHMGRelayedEvent<T>(T Args);
