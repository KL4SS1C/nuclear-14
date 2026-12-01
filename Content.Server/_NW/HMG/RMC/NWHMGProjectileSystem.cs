using Content.Shared._NW.HMG.RMC;
using Content.Shared.Mobs.Components;
using Content.Shared.Projectiles;
using Robust.Shared.GameObjects;
using Robust.Shared.Random;

namespace Content.Server._NW.HMG.RMC;

/// <summary>
/// Adapts the RMC damage/accuracy distance curves to native projectiles and mobs.
/// No IFF or friendly-fire exemption; objects use normal projectile collisions.
/// </summary>
public sealed class NWHMGProjectileSystem : EntitySystem
{
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly IRobustRandom _random = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<NWHMGProjectileComponent, MapInitEvent>(OnInit);
        SubscribeLocalEvent<NWHMGProjectileComponent, ProjectileHitEvent>(OnHit);
        SubscribeLocalEvent<ProjectilePreventCollideEvent>(OnCollide);
    }

    private void OnInit(Entity<NWHMGProjectileComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.Origin = _transform.GetMapCoordinates(ent);
    }

    private float Distance(NWHMGProjectileComponent comp, EntityUid target)
    {
        var coords = _transform.GetMapCoordinates(target);
        return coords.MapId == comp.Origin.MapId ? (coords.Position - comp.Origin.Position).Length() : 0;
    }

    private void OnHit(Entity<NWHMGProjectileComponent> ent, ref ProjectileHitEvent args)
    {
        var total = args.Damage.GetTotal().Float();
        if (total <= 0) return;
        var distance = Distance(ent.Comp, args.Target);
        // Same two sequential falloff thresholds as RMC, retaining at least 5% damage.
        var remaining = Math.Max(total * 0.05f, total - Math.Max(0, distance - 1) * ent.Comp.DamageFalloff);
        remaining = Math.Max(total * 0.05f, remaining - Math.Max(0, distance - ent.Comp.MaxRange) * 9999);
        args.Damage *= remaining / total;
    }

    private void OnCollide(ref ProjectilePreventCollideEvent args)
    {
        if (args.Cancelled || !TryComp<NWHMGProjectileComponent>(args.Projectile.Owner, out var comp) ||
            !HasComp<MobStateComponent>(args.OtherEntity)) return;
        if (comp.Dodged.Contains(args.OtherEntity))
        {
            args.Cancelled = true;
            return;
        }
        var distance = Distance(comp, args.OtherEntity);
        var accuracy = comp.BaseAccuracy;
        if (comp.M2c)
            accuracy -= Math.Max(0, distance - 6) * 15 - Math.Max(0, distance - 7) * 15 + Math.Max(0, distance - 10) * 10;
        else
            accuracy -= Math.Max(0, distance - 8) * 10;
        if (_random.Prob(Math.Clamp(accuracy, 5, 100) / 100f)) return;
        comp.Dodged.Add(args.OtherEntity);
        args.Cancelled = true;
    }
}
