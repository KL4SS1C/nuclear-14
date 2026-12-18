using Robust.Shared.GameStates;

namespace Content.Shared._NW.Vehicles;

/// <summary>Exterior straps 2 and 3 share the hull. Seats 0 and 1 belong to the separate cab map.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class NWPickupBedComponent : Component
{
}
