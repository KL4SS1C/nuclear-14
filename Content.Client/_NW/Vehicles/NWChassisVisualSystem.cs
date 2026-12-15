using Content.Shared._NW.Vehicles;
using Robust.Client.GameObjects;

namespace Content.Client._NW.Vehicles;

public sealed class NWChassisVisualSystem : EntitySystem
{
    [Dependency] private readonly SpriteSystem _sprites = default!;
    private readonly Dictionary<EntityUid, (int Original, int Applied)> _depths = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<NWVehicleRideSurfaceRiderComponent, ComponentRemove>(OnDismount);
    }

    public override void FrameUpdate(float frameTime)
    {
        var query = EntityQueryEnumerator<NWVehicleRideSurfaceRiderComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var rider, out var sprite))
        {
            if (!TryComp<NWVehicleRideSurfaceComponent>(rider.Vehicle, out var deck))
                continue;
            if (!_depths.TryGetValue(uid, out var saved) || saved.Applied != sprite.DrawDepth)
                _depths[uid] = (sprite.DrawDepth, deck.RiderDrawDepth);
            if (sprite.DrawDepth != deck.RiderDrawDepth)
                _sprites.SetDrawDepth((uid, sprite), deck.RiderDrawDepth);
        }
    }

    private void OnDismount(Entity<NWVehicleRideSurfaceRiderComponent> ent, ref ComponentRemove args)
    {
        if (_depths.Remove(ent.Owner, out var saved) && TryComp<SpriteComponent>(ent.Owner, out var sprite) &&
            sprite.DrawDepth == saved.Applied)
            _sprites.SetDrawDepth((ent.Owner, sprite), saved.Original);
    }
}
