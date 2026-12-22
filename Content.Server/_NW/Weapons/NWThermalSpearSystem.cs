using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Shared.Item.ItemToggle.Components;
using Content.Shared.Weapons.Melee.Events;

namespace Content.Server._NW.Weapons;

[RegisterComponent]
public sealed partial class NWThermalSpearComponent : Component { }

public sealed class NWThermalSpearSystem : EntitySystem
{
    [Dependency] private readonly FlammableSystem _fire = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<NWThermalSpearComponent, MeleeHitEvent>(OnHit);
    }

    private void OnHit(EntityUid uid, NWThermalSpearComponent component, MeleeHitEvent args)
    {
        if (!TryComp<ItemToggleComponent>(uid, out var toggle) || !toggle.Activated)
            return;

        foreach (var target in args.HitEntities)
        {
            if (!TryComp<FlammableComponent>(target, out var flammable))
                continue;

            _fire.AdjustFireStacks(target, 1f, flammable);
            _fire.Ignite(target, uid, flammable, args.User);
        }
    }
}
