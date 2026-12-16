using Robust.Shared.GameStates;

namespace Content.Shared._NW.Vehicles;

/// Two front seats on the hull itself. The vehicle owns local rider offsets.
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class NWOpenVehicleComponent : Component
{
    [DataField, AutoNetworkedField] public int Doors;
    [AutoNetworkedField] public EntityUid? Passenger;
    public EntityUid? IgnitionAction;
    public EntityUid? GearAction;
    public EntityUid? LightsAction;
}
