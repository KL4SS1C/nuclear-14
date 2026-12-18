using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.Nutrition.EntitySystems;
using Robust.Shared.Containers;

namespace Content.Server._NW.Kitchen;

[RegisterComponent]
public sealed partial class NWCoffeeDispenserComponent : Component
{
}

public sealed class NWCoffeeDispenserSystem : EntitySystem
{
    [Dependency] private readonly SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private readonly OpenableSystem _openable = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<NWCoffeeDispenserComponent, EntInsertedIntoContainerMessage>(OnInserted);
    }

    private void OnInserted(EntityUid uid, NWCoffeeDispenserComponent component, EntInsertedIntoContainerMessage args)
    {
        if (args.Container.ID != "cup_slot" || _openable.IsClosed(args.Entity) ||
            !_solutions.TryGetRefillableSolution(args.Entity, out var target, out var drink) ||
            drink.AvailableVolume <= 0 || drink.Volume != drink.GetTotalPrototypeQuantity("Coffee"))
            return;

        // A serving fills a standard NW glass. Larger vessels need another insertion.
        _solutions.TryAddReagent(target.Value, "Coffee", FixedPoint2.Min(drink.AvailableVolume, 30));
    }
}
