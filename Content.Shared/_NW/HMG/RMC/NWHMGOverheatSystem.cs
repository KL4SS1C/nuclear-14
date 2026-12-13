using Content.Shared.Damage;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Shared._NW.HMG.RMC;

public sealed class NWHMGOverheatSystem : EntitySystem
{
    [Dependency] private readonly SharedAudioSystem _audio = default!;
    [Dependency] private readonly IGameTiming _time = default!;
    [Dependency] private readonly INetManager _net = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<NWHMGOverheatComponent, GunShotEvent>(OnGunShot);
        SubscribeLocalEvent<NWHMGOverheatComponent, ShotAttemptedEvent>(OnAttemptShoot);
        SubscribeLocalEvent<NWHMGOverheatComponent, NWHMGTryGainHeatEvent>(OnTryGainHeat);
        SubscribeLocalEvent<NWHMGOverheatComponent, NWHMGOverheatedEvent>(OnOverheated);
    }

    private void OnAttemptShoot(Entity<NWHMGOverheatComponent> ent, ref ShotAttemptedEvent args)
    {
        if (ent.Comp.OverHeated)
            args.Cancel();
    }

    private void OnGunShot(Entity<NWHMGOverheatComponent> ent, ref GunShotEvent args)
    {
        var ev = new NWHMGTryGainHeatEvent(ent.Comp.HeatPerShot);
        RaiseLocalEvent(ent, ref ev);
    }

    private void OnTryGainHeat(Entity<NWHMGOverheatComponent> ent, ref NWHMGTryGainHeatEvent args)
    {
        ent.Comp.Heat = MathF.Max(0, ent.Comp.Heat + args.HeatGained);
        Dirty(ent);

        var heatGainedEvent = new NWHMGHeatGainedEvent(ent.Comp.Heat);
        RaiseLocalEvent(ent, ref heatGainedEvent);

        if (ent.Comp.Heat < ent.Comp.MaxHeat)
            return;

        var overheatEvent = new NWHMGOverheatedEvent(true, ent.Comp.Damage);
        RaiseLocalEvent(ent, ref overheatEvent);
    }

    private void OnOverheated(Entity<NWHMGOverheatComponent> ent, ref NWHMGOverheatedEvent args)
    {
        if (!args.OverHeated)
        {
            ent.Comp.OverHeated = false;
            var heatLost =  ent.Comp.Heat * ent.Comp.EmergencyCooldownMultiplier - ent.Comp.Heat;
            var ev = new NWHMGTryGainHeatEvent(heatLost);
            RaiseLocalEvent(ent, ref ev);
        }
        else
        {
            ent.Comp.OverHeated = true;
            ent.Comp.OverHeatedAt = _time.CurTime;
            if (_net.IsServer)
                _audio.PlayPvs(ent.Comp.OverheatSound, ent);
        }

        Dirty(ent);
    }

    public override void Update(float frameTime)
    {
        var query = EntityQueryEnumerator<NWHMGOverheatComponent>();

        while (query.MoveNext(out var uid, out var component))
        {
            if (component.Heat == 0)
                continue;

            if (!component.OverHeated)
            {
                var ev = new NWHMGTryGainHeatEvent(-(component.CooldownRate * frameTime));
                RaiseLocalEvent(uid, ref ev);
            }
            else
            {
                if (_time.CurTime > component.OverHeatedAt + component.EmergencyCooldownDelay)
                {
                    var ev = new NWHMGOverheatedEvent(false);
                    RaiseLocalEvent(uid, ref ev);
                }
            }
        }
    }
}

[ByRefEvent]
public record struct NWHMGTryGainHeatEvent(float HeatGained);

[ByRefEvent]
public record struct NWHMGHeatGainedEvent(float CurrentHeat);

/// <summary>
///     Raised when a weapon with the <see cref="NWHMGOverheatComponent"/> changes its overheated state.
/// </summary>
/// <param name="OverHeated">True if the weapon is overheated, false if it has cooled down instead.</param>
/// <param name="Damage">The amount of damage to deal to the weapon</param>
[ByRefEvent]
public record struct NWHMGOverheatedEvent(bool OverHeated, DamageSpecifier? Damage = null);
