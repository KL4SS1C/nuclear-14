using System.Numerics;
using Robust.Shared.Maths;
using Content.Shared._NW.Vehicles;
using Content.Shared.Verbs;
using Robust.Shared.Containers;

namespace Content.Server._NW.Vehicles;

public sealed partial class NWVehicleSystem
{
    private void InitializeOpenVehicles()
    {
        SubscribeLocalEvent<NWOpenVehicleComponent, MapInitEvent>(OnOpenInit);
        SubscribeLocalEvent<NWOpenVehicleComponent, GetVerbsEvent<InteractionVerb>>(OnOpenVerb);
        SubscribeLocalEvent<NWOpenVehicleComponent, NWVehicleIgnitionActionEvent>(OnOpenKey);
        SubscribeLocalEvent<NWOpenVehicleComponent, NWVehicleCabinGearActionEvent>(OnOpenGear);
        SubscribeLocalEvent<NWOpenVehicleComponent, NWVehicleCabinLightsActionEvent>(OnOpenLights);
    }

    private void OnOpenInit(Entity<NWOpenVehicleComponent> ent, ref MapInitEvent args)
    {
        var vehicle = Comp<NWVehicleComponent>(ent);
        if (!string.IsNullOrEmpty(vehicle.IgnitionLockCode)) return;
        var pos = Transform(ent).Coordinates;
        var slot = _container.EnsureContainer<ContainerSlot>(ent.Owner, IgnitionSlot);
        if (slot.ContainedEntity == null)
        {
            var key = Spawn("NWvehicleIgnitionKey", pos);
            if (!_container.Insert(key, slot))
                QueueDel(key);
        }
        EnsureVehicleKey((ent.Owner, vehicle), pos);
    }

    private void OnOpenVerb(Entity<NWOpenVehicleComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract) return;
        var user = args.User;
        for (var i = 0; i < 3; i++)
        {
            var index = i;
            var door = Loc.GetString($"nw-jeep-door-{i}");
            var verb = (ent.Comp.Doors & (1 << i)) == 0 ? "nw-jeep-open" : "nw-jeep-close";
            args.Verbs.Add(new InteractionVerb
            {
                Text = Loc.GetString(verb, ("door", door)),
                Act = () => ToggleJeepDoor(ent.Owner, user, index)
            });
        }
        args.Verbs.Add(new InteractionVerb
        {
            Text = Loc.GetString("nw-jeep-seats"),
            Act = () => OpenJeepSeats(ent.Owner, user),
        });
    }

    private bool OpenJeepSeats(EntityUid hull, EntityUid user)
    {
        if (!_inspectionBlocker.CanInteract(user, hull) ||
            !_inspectionInteraction.InRangeAndAccessible(user, hull) ||
            !TryComp<NWVehicleComponent>(hull, out var vehicle)) return false;
        UpdateUi((hull, vehicle));
        return _ui.TryOpenUi(hull, NWVehicleUiKey.Key, user);
    }

    private void ToggleJeepDoor(EntityUid hull, EntityUid user, int index)
    {
        if (!TryComp<NWOpenVehicleComponent>(hull, out var open) ||
            !_inspectionBlocker.CanInteract(user, hull) ||
            !_inspectionInteraction.InRangeAndAccessible(user, hull)) return;
        open.Doors ^= 1 << index;
        Dirty(hull, open);
    }

    private bool UseJeepDoor(EntityUid hull, EntityUid user)
    {
        var v = Comp<NWVehicleComponent>(hull);
        if (!_inspectionBlocker.CanInteract(user, hull) ||
            !_inspectionInteraction.InRangeAndAccessible(user, hull)) return false;
        if (GetSeatIndex(v, user) is { } own)
        {
            ToggleJeepDoor(hull, user, own);
            return true;
        }
        var delta = _transform.GetWorldPosition(user) - _transform.GetWorldPosition(hull);
        var local = (-_transform.GetWorldRotation(hull)).RotateVec(delta);
        var seat = local.Y > MathF.Abs(local.X) ? 2 : local.X > 0 ? 0 : 1;
        if (v.State != NWVehicleState.Parked) return OpenJeepSeats(hull, user);
        if ((Comp<NWOpenVehicleComponent>(hull).Doors & (1 << seat)) == 0)
            ToggleJeepDoor(hull, user, seat);
        else if (!IsValidSeat(v, seat) || v.SeatOccupants[seat] != null)
            return OpenJeepSeats(hull, user);
        else
        {
            var board = new NWVehicleSelectSeatMessage(seat) { Actor = user };
            OnSelectSeat((hull, v), ref board);
        }
        return true;
    }

    private void SetJeepSeat(Entity<NWVehicleComponent> ent, EntityUid user, int seat)
    {
        var open = Comp<NWOpenVehicleComponent>(ent);
        open.Passenger = ent.Comp.SeatOccupants[1];
        open.Doors |= 1 << seat;
        Dirty(ent.Owner, open);
        if (ent.Comp.SeatOccupants[seat] == user)
            _transform.SetLocalPosition(user, seat == 2 ? new Vector2(0, .75f)
                : new Vector2(seat == 0 ? .3125f : -.3125f, .25f));
    }

    private void OnOpenKey(Entity<NWOpenVehicleComponent> ent, ref NWVehicleIgnitionActionEvent args)
    {
        var v = Comp<NWVehicleComponent>(ent);
        if (args.Handled || v.Pilot != args.Performer || _mobState.IsIncapacitated(args.Performer)) return;
        args.Handled = true;
        if (v.State != NWVehicleState.Parked)
            CabinNotice(args.Performer, "nw-vehicle-key-stop-first");
        else if (InsertedKey(ent.Owner) != null)
            ReturnIgnitionKey((ent.Owner, v), args.Performer);
        else
            InsertIgnitionKey((ent.Owner, v));
    }

    private void OnOpenGear(Entity<NWOpenVehicleComponent> ent, ref NWVehicleCabinGearActionEvent args)
    {
        var v = Comp<NWVehicleComponent>(ent);
        if (args.Handled || v.Pilot != args.Performer || _mobState.IsIncapacitated(args.Performer)) return;
        args.Handled = true;
        v.LowGear = !v.LowGear;
        Dirty(ent.Owner, v);
        UpdateUi((ent.Owner, v));
        CabinNotice(args.Performer, v.LowGear ? "nw-vehicle-gear-low" : "nw-vehicle-gear-high");
    }

    private void OnOpenLights(Entity<NWOpenVehicleComponent> ent, ref NWVehicleCabinLightsActionEvent args)
    {
        var v = Comp<NWVehicleComponent>(ent);
        if (args.Handled || v.Pilot != args.Performer || _mobState.IsIncapacitated(args.Performer)) return;
        args.Handled = true;
        v.LightsEnabled = !v.LightsEnabled;
        _vehicleLights.SetEnabled(ent.Owner, v.LightsEnabled);
        Dirty(ent.Owner, v);
        UpdateUi((ent.Owner, v));
    }
}
