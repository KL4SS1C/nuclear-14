using Robust.Shared.Map;

namespace Content.Shared._NW.HMG.RMC;

/// <summary>
/// RMC HMG distance curves, evaluated authoritatively by the server.
/// Nuclear-14's armor remains authoritative; RMC armor ratings are not interchangeable.
/// </summary>
[RegisterComponent]
public sealed partial class NWHMGProjectileComponent : Component
{
    [DataField] public float MaxRange = 22;
    [DataField] public float DamageFalloff = 1;
    [DataField] public float BaseAccuracy = 105;
    [DataField] public bool M2c;
    public MapCoordinates Origin = MapCoordinates.Nullspace;
    public readonly HashSet<EntityUid> Dodged = new();
}
