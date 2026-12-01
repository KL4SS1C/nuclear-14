using System.Numerics;
using Content.Shared._NW.HMG.RMC;
using Content.Shared.Buckle;
using Content.Shared.Foldable;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Verbs;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._NW;

[TestFixture]
public sealed class NWHMGTests
{
    [Test]
    public async Task PrototypesLoadOnBothSides()
    {
        await using var pair = await PoolManager.GetServerClient();
        string[] ids = { "NWHMGM2C", "NWHMGM2CLoaded", "NWHMGML66D", "NWHMGML66DLoaded",
            "NWHMGML66DTripod", "NWHMGML66DNestMetal", "NWHMGML66DNestSandbag",
            "NWHMGM2CWeapon", "NWHMGM2CWeaponLoaded", "NWHMGML66DWeapon", "NWHMGML66DWeaponLoaded",
            "NWHMGML66DWeaponScoped", "NWHMGM2CMagazine", "NWHMGML66DMagazine", "NWHMGML66DMagazineLarge",
            "NWHMGML66DMagazineEmpty", "NWHMGM2CCartridge", "NWHMGML66DCartridge", "NWHMGML66DCartridgeOffset",
            "NWHMGM2CBullet", "NWHMGML66DBullet", "NWHMGActionDismount" };
        await pair.Server.WaitAssertion(() =>
        {
            var prototypes = pair.Server.ResolveDependency<IPrototypeManager>();
            foreach (var id in ids) Assert.That(prototypes.HasIndex<EntityPrototype>(id), Is.True, id);
        });
        await pair.Client.WaitAssertion(() =>
        {
            var prototypes = pair.Client.ResolveDependency<IPrototypeManager>();
            foreach (var id in ids) Assert.That(prototypes.HasIndex<EntityPrototype>(id), Is.True, id);
        });
        await pair.CleanReturnAsync();
    }

    [TestCase("NWHMGM2CLoaded", "NWHMGM2CMagazine", 125)]
    [TestCase("NWHMGML66DLoaded", "NWHMGML66DMagazine", 700)]
    public async Task DeployOperateReloadAndPack(string prototype, string magazine, int capacity)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.ResolveDependency<IEntityManager>();
        var hands = em.System<SharedHandsSystem>();
        var mounts = em.System<SharedNWHMGMountSystem>();
        var guns = em.System<SharedGunSystem>();
        var buckle = em.System<SharedBuckleSystem>();
        EntityUid user = default, mountUid = default;
        await server.WaitAssertion(() =>
        {
            var maps = em.System<SharedMapSystem>();
            for (var x = -5; x <= 5; x++)
            for (var y = -5; y <= 5; y++)
                maps.SetTile(map.Grid, new Vector2i(x, y), map.Tile.Tile);
            var gravity = em.EnsureComponent<Content.Shared.Gravity.GravityComponent>(map.Grid);
            gravity.Inherent = true;
            gravity.EnabledVV = true;
            user = em.SpawnEntity("MobHuman", map.GridCoords);
            // The test grid has no atmosphere; do not let suffocation cancel weapon DoAfters.
            em.EnsureComponent<Content.Shared.Damage.Components.GodmodeComponent>(user);
            mountUid = em.SpawnEntity(prototype, map.GridCoords);
            Assert.That(hands.TryPickupAnyHand(user, mountUid), Is.True);
            em.EventBus.RaiseLocalEvent(mountUid, new UseInHandEvent(user));
        });
        await pair.RunSeconds(2);
        await server.WaitAssertion(() =>
        {
            var mount = em.GetComponent<NWHMGMountComponent>(mountUid);
            Assert.That(em.GetComponent<TransformComponent>(mountUid).Anchored, Is.True);
            Assert.That(em.GetComponent<FoldableComponent>(mountUid).IsFolded, Is.False);
            if (mount.User == null)
                Assert.That(buckle.TryBuckle(user, user, mountUid, popup: false), Is.True);
            Assert.That(guns.TryGetGun(user, out var gun, out var gunComp), Is.True);
            Assert.That(gun, Is.EqualTo(mount.MountedEntity));
            Assert.That(mounts.TryGetWeaponAmmo(mountUid, out var count, out _), Is.True);
            Assert.That(count, Is.EqualTo(capacity));
            var xf = em.GetComponent<TransformComponent>(mountUid);
            var aiming = em.System<NWHMGWeaponSystem>();
            var transform = em.System<SharedTransformSystem>();
            var origin = transform.GetMapCoordinates(mountUid);
            var target = new MapCoordinates(origin.Position + new Vector2(4, 0), origin.MapId);
            var combat = em.System<Content.Shared.CombatMode.SharedCombatModeSystem>();
            combat.SetInCombatMode(user, false);
            Assert.That(aiming.TryAim(user, gun, target), Is.False, "No aiming outside combat mode");
            combat.SetInCombatMode(user, true);
            Assert.That(aiming.TryAim(user, gun, target), Is.True, "Aim must rotate before firing");
            Assert.That(transform.GetWorldRotation(mountUid).ToWorldVec().X, Is.EqualTo(1).Within(0.001));
            var muzzle = transform.ToMapCoordinates(aiming.GetMuzzleCoordinates(gun));
            Assert.That(muzzle.Position.X - origin.Position.X, Is.EqualTo(0.45f).Within(0.001));
            Assert.That(muzzle.Position.Y, Is.EqualTo(origin.Position.Y).Within(0.001));
            Assert.That(aiming.TryAim(mountUid, gun, target), Is.False, "Non-operator cannot aim");
            var destination = transform.ToCoordinates(target);
            guns.AttemptShoot(user, gun, gunComp!, destination);
            mounts.TryGetWeaponAmmo(mountUid, out count, out _);
            Assert.That(count, Is.EqualTo(capacity - 1));
        });
        // Native buckling has a short cooldown before the operator can leave again.
        await pair.RunSeconds(1);
        await server.WaitAssertion(() =>
        {
            Assert.That(buckle.TryUnbuckle(user, user, popup: false), Is.True);
            Assert.That(guns.TryGetGun(user, out _, out _), Is.False);
            var ammo = em.SpawnEntity(magazine, map.GridCoords);
            Assert.That(hands.TryPickupAnyHand(user, ammo), Is.True);
            var xf = em.GetComponent<TransformComponent>(mountUid);
            em.EventBus.RaiseLocalEvent(mountUid, new InteractUsingEvent(user, ammo, mountUid, xf.Coordinates));
            mounts.TryGetWeaponAmmo(mountUid, out var count, out _);
            Assert.That(count, Is.EqualTo(capacity));
            // Put the old box down before requesting the packing DoAfter.
            var oldBox = em.GetComponent<Content.Shared.Hands.Components.HandsComponent>(user).Hands.Values
                .Select(h => h.HeldEntity).FirstOrDefault(e => e != null);
            if (oldBox != null) hands.TryDrop(user, oldBox.Value);
        });
        // Let any post-unbuckle collision displacement settle before the stationary packing action.
        await pair.RunSeconds(1);
        await server.WaitAssertion(() =>
        {
            var verbs = em.System<SharedVerbSystem>().GetLocalVerbs(mountUid, user, typeof(AlternativeVerb));
            var pack = verbs.Single(v => v.Text == "Undeploy");
            pack.Act!();
        });
        await pair.RunSeconds(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<FoldableComponent>(mountUid).IsFolded, Is.True);
            Assert.That(em.GetComponent<TransformComponent>(mountUid).Anchored, Is.False);
            Assert.That(hands.IsHolding(user, mountUid), Is.True);
        });
        await pair.CleanReturnAsync();
    }
}
