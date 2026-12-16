using Content.Shared.Interaction;
using Content.Shared._NW.Vehicles;
using Content.Shared.Buckle;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests;

[TestFixture]
public sealed class NWJeepTest
{
    [Test]
    public async Task BoardJeep()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var outside = await pair.CreateTestMap();
        var server = pair.Server;
        EntityUid hull = default, driver = default, rider = default, rear = default;
        await server.WaitPost(() =>
        {
            var em = server.EntMan;
            var maps = em.System<SharedMapSystem>();
            for (int x=-5;x<=5;x++) for(int y=-5;y<=5;y++)
                maps.SetTile(outside.Grid,new EntityCoordinates(outside.Grid,x,y),outside.Tile.Tile);
            hull = em.SpawnEntity("NWvehicleJeepGunner",outside.GridCoords);
            driver = em.SpawnEntity("MobHuman",new EntityCoordinates(outside.Grid,1.35f,0));
            rider = em.SpawnEntity("MobHuman",new EntityCoordinates(outside.Grid,-1.35f,0));
            Assert.That(em.HasComponent<NWVehicleCabinComponent>(hull),Is.False);
            var vehicle = em.GetComponent<NWVehicleComponent>(hull);
            Assert.That(vehicle.IgnitionLockCode,Is.Not.Null);
            var hand = new InteractHandEvent(driver,hull);
            em.EventBus.RaiseLocalEvent(hull,ref hand);
            Assert.That(hand.Handled,Is.True);
            rear = em.SpawnEntity("MobHuman",new EntityCoordinates(outside.Grid,0,1.42f));
            for (var pass=0; pass<2; pass++)
            {
                var gate = new InteractHandEvent(rear,hull);
                em.EventBus.RaiseLocalEvent(hull,ref gate);
                Assert.That(gate.Handled,Is.True);
            }
            Assert.That(em.GetComponent<NWOpenVehicleComponent>(hull).Doors & 4,Is.EqualTo(4));
            var left = new NWVehicleSelectSeatMessage(0) { Actor = driver };
            var right = new NWVehicleSelectSeatMessage(1) { Actor = rider };
            em.EventBus.RaiseLocalEvent(hull,ref left);
            em.EventBus.RaiseLocalEvent(hull,ref right);
        });
        await pair.RunTicksSync(360);
        await server.WaitPost(() =>
        {
            var em=server.EntMan;
            var vehicle = em.GetComponent<NWVehicleComponent>(hull);
            Assert.That(vehicle.SeatOccupants[1], Is.EqualTo(rider));
            Assert.That(vehicle.Pilot,Is.EqualTo(driver));
            Assert.That(vehicle.Gunner,Is.EqualTo(rear));
            Assert.That(em.System<Content.Shared.Weapons.Ranged.Systems.SharedGunSystem>().TryGetGun(rear,out var mount,out _),Is.True);
            Assert.That(mount,Is.EqualTo(hull));
            var start = new NWVehicleStartActionEvent { Performer = driver };
            em.EventBus.RaiseLocalEvent(hull,ref start);
            Assert.That(vehicle.State,Is.EqualTo(NWVehicleState.Starting));
        });
        await pair.RunTicksSync(215);
        await server.WaitPost(() =>
        {
            var v = server.EntMan.GetComponent<NWVehicleComponent>(hull);
            Assert.That(v.State, Is.EqualTo(NWVehicleState.Running));
            v.HeldInputs = NWVehicleControlInput.Right;
        });
        await pair.RunTicksSync(18);
        await server.WaitPost(() =>
        {
            var em=server.EntMan;
            Assert.That(em.GetComponent<TransformComponent>(driver).ParentUid,Is.EqualTo(hull));
            Assert.That(em.GetComponent<TransformComponent>(rider).ParentUid,Is.EqualTo(hull));
            Assert.That(em.GetComponent<TransformComponent>(driver).LocalPosition.X,Is.Positive);
            Assert.That(em.GetComponent<TransformComponent>(rider).LocalPosition.X,Is.Negative);
            Assert.That(em.HasComponent<NWVehicleHiddenOccupantComponent>(driver),Is.False);
            Assert.That(em.GetComponent<TransformComponent>(hull).LocalPosition.X, Is.GreaterThan(outside.GridCoords.Position.X));
            var buckle = em.System<SharedBuckleSystem>();
            Assert.That(buckle.TryUnbuckle(driver,driver),Is.True);
            Assert.That(buckle.TryUnbuckle(rider,rider),Is.True);
            Assert.That(em.GetComponent<NWVehicleComponent>(hull).State,Is.EqualTo(NWVehicleState.Parked));
            Assert.That(buckle.TryUnbuckle(rear,rear),Is.True);
            Assert.That(em.GetComponent<NWVehicleComponent>(hull).Gunner,Is.Null);
            em.DeleteEntity(rear);
            em.DeleteEntity(driver);
            em.DeleteEntity(rider);
            em.DeleteEntity(hull);
        });
        await pair.CleanReturnAsync();
    }
}
