using Content.Shared._NW.HMG.RMC;
using Robust.Shared.Player;
namespace Content.Server._NW.HMG;
public sealed partial class NWHMGAimSystem : EntitySystem
{
    [Dependency] private readonly NWHMGWeaponSystem _weapons = default!;
    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<NWHMGAimRequest>(OnAim);
    }
    private void OnAim(NWHMGAimRequest message, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is {} user)
            _weapons.TryAim(user, GetEntity(message.Gun), message.Target);
    }
}
