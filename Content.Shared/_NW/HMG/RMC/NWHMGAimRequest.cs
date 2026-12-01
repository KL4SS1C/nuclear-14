using Robust.Shared.Map;
using Robust.Shared.Serialization;
namespace Content.Shared._NW.HMG.RMC;
[Serializable, NetSerializable]
public sealed class NWHMGAimRequest(NetEntity gun, MapCoordinates target) : EntityEventArgs
{
    public readonly NetEntity Gun = gun;
    public readonly MapCoordinates Target = target;
}
