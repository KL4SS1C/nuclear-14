using System.Numerics;
using Content.Shared.Projectiles;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Events;
using Robust.Shared.Random;

namespace Content.Server._NW.Sandbags;

[RegisterComponent]
public sealed partial class NWSandbagCoverComponent : Component
{
    [DataField] public float BlockChance = 0.55f;
}

// Directional cover adapted from CMU14's DirectionalBulletBlockerSystem.
public sealed class NWSandbagCoverSystem : EntitySystem
{
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly IRobustRandom _random = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<NWSandbagCoverComponent, PreventCollideEvent>(OnPreventCollide);
    }

    private void OnPreventCollide(Entity<NWSandbagCoverComponent> ent, ref PreventCollideEvent args)
    {
        if (args.Cancelled || !HasComp<ProjectileComponent>(args.OtherEntity) ||
            !TryComp<PhysicsComponent>(args.OtherEntity, out var physics))
            return;

        var velocity = physics.LinearVelocity;
        if (velocity.LengthSquared() < 0.001f)
            return;

        // The south edge of the unrotated sprite faces the attacker.
        var front = _transform.GetWorldRotation(ent.Owner).RotateVec(-Vector2.UnitY);
        if (Vector2.Dot(velocity, front) > 0f || _random.NextFloat() > ent.Comp.BlockChance)
            args.Cancelled = true;
    }
}
