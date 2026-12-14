using Content.Server._NW.ZMapping;
using Robust.Shared.Console;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._NW;

[TestFixture]
public sealed class NWOfficial298Test
{
    [Test]
    public async Task SaveAndReloadThreeFloors()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        await server.WaitPost(() =>
        {
            var editor = server.EntMan.System<NWZEditorSystem>();
            var console = server.ResolveDependency<IConsoleHost>();
            var fs = server.ResolveDependency<IResourceManager>().UserData;
            var starter = new ResPath("/Maps/_NW/ZMapping/StarterProject.yml");
            Assert.That(editor.TryLoadBundle(starter, new MapId(810), out _, out var error), Is.True, error);
            console.ExecuteCommand("savemap 810 /nw298.yml");
            var bundle = new ResPath("/nw298.yml");
            Assert.That(fs.ReadAllText(bundle), Does.Contain("nwZBundle"));
            for (var i = 0; i < 3; i++)
            {
                var native = fs.ReadAllText(new ResPath($"/nw298_Z{i}.yml"));
                Assert.That(native, Does.Contain("entities:").And.Not.Contain("NWZEditorFloor").And.Not.Contain("nwZBundle"));
            }
            Assert.That(editor.TryLoadBundle(bundle, new MapId(820), out _, out error), Is.True, error);
            var maps = server.EntMan.System<SharedMapSystem>();
            var floors = editor.GetFloors(maps.GetMap(new MapId(820)));
            Assert.That(floors, Has.Count.EqualTo(3));
            var top = server.EntMan.GetComponent<TransformComponent>(floors![2]).MapID;
            console.ExecuteCommand($"savemap {top} /from-top.yml");
            var saved = new ResPath("/from-top.yml");
            Assert.That(editor.TryLoadBundle(saved, new MapId(830), out _, out error), Is.True, error);
            Assert.That(editor.GetFloors(maps.GetMap(new MapId(830))), Has.Count.EqualTo(3));
            maps.CreateMap(out var plain, false);
            console.ExecuteCommand($"savemap {plain} /plain.yml");
            Assert.That(fs.ReadAllText(new ResPath("/plain.yml")), Does.Not.Contain("nwZBundle"));
        });
        await pair.CleanReturnAsync();
    }
}
