using Content.Client.IconSmoothing;
using Content.IntegrationTests.Fixtures;
using Content.Shared._RMC14.Xenonids.Hive;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.CMU14.BugReports;

[TestFixture]
public sealed class CMUGardenWeedTintTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    [TestCase("CMUAlphaHive", "#ff4040")]
    [TestCase("CMUBravoHive", "#ffff80")]
    public async Task GardenTintSurvivesRandomizationAndHiveColor(string hiveId, string color)
    {
        var map = await Pair.CreateTestMap();
        string[] variants = ["XenoWeeds", "XenoHardyWeeds", "XenoHardyWeedsSource", "XenoHardyWeedsSourceHidden"];
        var weeds = new NetEntity[variants.Length];
        await Server.WaitAssertion(() =>
        {
            var hives = Server.System<SharedXenoHiveSystem>();
            var hive = SSpawnAtPosition(hiveId, map.GridCoords);
            var maps = Server.System<SharedMapSystem>();
            Server.PlayerMan.SetAttachedEntity(ServerSession!, SSpawnAtPosition("CMMobHuman", map.GridCoords));
            for (var x = 0; x <= 2 * variants.Length; x++)
                maps.SetTile(map.Grid, new Vector2i(x, 0), map.Tile.Tile);

            for (var i = 0; i < variants.Length; i++)
            {
                var tile = new Vector2i(i * 2 + 1, 0);
                var weed = SSpawnAtPosition(variants[i], maps.GridTileToLocal(map.Grid, map.Grid.Comp, tile));
                hives.SetHive(weed, hive);
                weeds[i] = SEntMan.GetNetEntity(weed);
            }
        });

        await Pair.RunUntilSynced();
        await Server.WaitAssertion(() =>
        {
            for (var i = 0; i < weeds.Length; i++)
                Assert.That(SEntMan.EntityExists(SEntMan.GetEntity(weeds[i])), Is.True, variants[i]);
        });
        await Client.WaitAssertion(() =>
        {
            Client.System<AppearanceSystem>().FrameUpdate(0);
            Client.System<IconSmoothSystem>().FrameUpdate(0);
            for (var i = 0; i < weeds.Length; i++)
            {
                var uid = CEntMan.GetEntity(weeds[i]);
                Assert.That(CEntMan.EntityExists(uid), Is.True, variants[i]);
                var sprite = CEntMan.GetComponent<SpriteComponent>(uid);
                Assert.That(sprite.Color, Is.EqualTo(Color.FromHex(color)), variants[i]);
                Assert.That(sprite[0].Color, Is.EqualTo(i == 0 ? Color.White : Color.FromHex("#a1a1a1")), variants[i]);
            }
        });
    }
}
