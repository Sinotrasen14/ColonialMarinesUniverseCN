using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared._RMC14.CCVar;
using Content.Shared._RMC14.Communications;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared._RMC14.Xenonids.ManageHive.Boons;
using Content.Shared._RMC14.Xenonids.Weeds;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.CMU14.BugReports;

// BUG-1057: a cluster on a tower before the takeover time had to be rebuilt to become a pylon
[TestFixture]
public sealed class ClusterTowerTakeoverTest : GameTest
{
    [TestCase(0, 0, true)]
    [TestCase(1, 0, true)]
    [TestCase(0, 1, true)]
    [TestCase(1, 1, true)]
    [TestCase(2, 1, false)]
    public async Task EarlyClusterBecomesPylonOnceTakeoverTimePasses(int x, int y, bool covered)
    {
        var map = await Pair.CreateTestMap();
        EntityUid tower = default;
        EntityUid weeds = default;
        await Server.WaitPost(() =>
        {
            Server.CfgMan.SetCVar(RMCCVars.RMCCommunicationTowerXenoTakeoverMinutes, 10000);
            var hive = SEntMan.SpawnEntity("CMXenoHive", map.GridCoords);
            var maps = Server.System<SharedMapSystem>();
            // Keep the diagonal and the outside tile connected to the same grid as the anchor.
            for (var u = 0; u < 3; u++)
            for (var v = 0; v < 2; v++)
                maps.SetTile(map.Grid, new Vector2i(u, v), map.Tile.Tile);

            tower = SEntMan.SpawnEntity("RMCCommunicationsTower", new EntityCoordinates(map.Grid.Owner, .5f, .5f));
            SEntMan.GetComponent<CommunicationsTowerComponent>(tower).State = CommunicationsTowerState.Broken;

            // Keep the source away from the footprint so only the seeded weed can trigger a takeover.
            maps.SetTile(map.Grid, new Vector2i(20, 0), map.Tile.Tile);
            var cluster = SEntMan.SpawnEntity("HiveClusterXeno", new EntityCoordinates(map.Grid.Owner, 20.5f, .5f));
            SEntMan.System<SharedXenoHiveSystem>().SetHive(cluster, hive);
            // the weed tile under the tower points back at the cluster that grew it
            weeds = SEntMan.SpawnEntity("XenoHiveWeedsCluster", new EntityCoordinates(map.Grid.Owner, x + .5f, y + .5f));
#pragma warning disable RA0002
            SEntMan.GetComponent<XenoWeedsComponent>(weeds).Source = cluster;
#pragma warning restore RA0002
        });

        await Pair.RunSeconds(6);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<TransformComponent>(weeds).GridUid, Is.EqualTo(map.Grid.Owner));
            Assert.That(SEntMan.GetComponent<CommunicationsTowerComponent>(tower).XenoControlled, Is.False);
            Assert.That(SEntMan.EntityQuery<HivePylonComponent>(), Is.Empty);
        });

        await Server.WaitPost(() => Server.CfgMan.SetCVar(RMCCVars.RMCCommunicationTowerXenoTakeoverMinutes, 0));
        await Pair.RunSeconds(6);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<CommunicationsTowerComponent>(tower).XenoControlled, Is.EqualTo(covered));
            Assert.That(SEntMan.EntityQuery<HivePylonComponent>().Count(), Is.EqualTo(covered ? 1 : 0));
        });

        await Server.WaitPost(() =>
            Server.CfgMan.SetCVar(RMCCVars.RMCCommunicationTowerXenoTakeoverMinutes,
                RMCCVars.RMCCommunicationTowerXenoTakeoverMinutes.DefaultValue));
    }
}
