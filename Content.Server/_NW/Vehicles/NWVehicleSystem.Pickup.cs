using Content.Shared._NW.Vehicles;
using Content.Shared.Buckle.Components;
using Content.Shared.Verbs;

namespace Content.Server._NW.Vehicles;

public sealed partial class NWVehicleSystem
{
    private void OnPickupBedVerbs(Entity<NWPickupBedComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract ||
            !TryComp<NWVehicleComponent>(ent, out var vehicle) ||
            !TryComp<BuckleComponent>(args.User, out var buckle))
            return;

        var user = args.User;
        var hull = ent.Owner;
        if (buckle.BuckledTo == hull)
        {
            args.Verbs.Add(new InteractionVerb
            {
                Text = Loc.GetString("nw-pickup-leave"),
                Act = () => _buckle.TryUnbuckle(user, user),
            });
            return;
        }

        if (buckle.Buckled || !CabinParked(hull))
            return;

        for (var index = 2; index <= 3; index++)
        {
            var seat = index;
            if (!IsValidSeat(vehicle, seat) || vehicle.SeatOccupants[seat] != null)
                continue;

            args.Verbs.Add(new InteractionVerb
            {
                Text = Loc.GetString(seat == 2 ? "nw-pickup-left" : "nw-pickup-right"),
                Act = () => BoardPickupBed(hull, user, seat),
            });
        }
    }

    private void BoardPickupBed(EntityUid hull, EntityUid user, int seat)
    {
        if (!HasComp<NWPickupBedComponent>(hull) || !TryComp<NWVehicleComponent>(hull, out var vehicle) ||
            !IsValidSeat(vehicle, seat) || vehicle.SeatOccupants[seat] != null ||
            !TryComp<BuckleComponent>(user, out var buckle) || buckle.Buckled ||
            !CabinParked(hull) || !_inspectionBlocker.CanInteract(user, hull) ||
            !_inspectionInteraction.InRangeAndAccessible(user, hull))
            return;

        _pendingSeatSelections[user] = seat;
        try
        {
            _buckle.TryBuckle(user, user, hull);
        }
        finally
        {
            _pendingSeatSelections.Remove(user);
        }
    }
}
