using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Shared._RMC14.Xenonids.Tail_Lash;
using Content.Shared.Stunnable;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.CMU14.Xenonids;

[TestFixture]
public sealed class CMUOppressorLashTest : GameTest
{
    [Test]
    public async Task LashStaysOnDeckThroughTranslationAndRotation()
    {
        var map = await Pair.CreateTestMap();
        EntityUid victim = default;
        EntityUid behind = default;
        await Server.WaitAssertion(() =>
        {
            var maps = Server.System<SharedMapSystem>();
            var transforms = Server.System<SharedTransformSystem>();
            for (var x = -2; x <= 2; x++)
            for (var y = -2; y <= 2; y++)
                maps.SetTile(map.Grid, new Vector2i(x, y), map.Tile.Tile);

            transforms.SetLocalPosition(map.Grid, new Vector2(120, -60));
            transforms.SetLocalRotation(map.Grid, Angle.FromDegrees(45));
            var xeno = SSpawnAtPosition("RMCXenoPraetorianOppressor", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            var target = new EntityCoordinates(map.Grid, 0.5f, 2.5f);
            victim = SSpawnAtPosition("CMMobHuman", target);
            behind = SSpawnAtPosition("CMMobHuman", new EntityCoordinates(map.Grid, 0.5f, -1.5f));
            SEntMan.EventBus.RaiseLocalEvent(xeno, new XenoTailLashActionEvent { Target = target, Performer = xeno });
            Assert.That(SComp<XenoTailLashComponent>(xeno).Area, Is.Not.Null, "The telegraph must find the deck.");
            transforms.SetLocalPosition(map.Grid, new Vector2(124, -60));
            transforms.SetLocalRotation(map.Grid, Angle.FromDegrees(90));
        });

        await Pair.RunTicksSync(25);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<StunnedComponent>(victim), Is.True);
            Assert.That(SEntMan.HasComponent<StunnedComponent>(behind), Is.False);
        });
    }
}
