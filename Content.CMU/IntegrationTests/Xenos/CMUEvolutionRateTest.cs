using Content.IntegrationTests.Fixtures;
using Content.Shared._RMC14.CCVar;
using Content.Shared._RMC14.Xenonids.Evolution;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared.CMU14.Xenomorphs.Hive;
using Content.Shared.FixedPoint;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.CMU14.Xenonids;

[TestFixture]
public sealed class CMUEvolutionRateTest : GameTest
{
    [TestCase(false, false)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public async Task NoPointsWithoutAnOvipositorUnlessTheQueenIsLocked(bool shrike, bool locked)
    {
        var map = await Pair.CreateTestMap();
        EntityUid drone = default;
        var config = Server.ResolveDependency<IConfigurationManager>();
        var oldMinutes = 0;

        await Server.WaitPost(() =>
        {
            // The ovipositor is needed from the start of the round.
            oldMinutes = config.GetCVar(RMCCVars.RMCEvolutionPointsRequireOvipositorMinutes);
            config.SetCVar(RMCCVars.RMCEvolutionPointsRequireOvipositorMinutes, -1);

            var hive = SEntMan.SpawnEntity("CMXenoHive", map.GridCoords);
            drone = SEntMan.SpawnEntity("CMXenoDrone", map.GridCoords);
            Server.System<SharedXenoHiveSystem>().SetHive(drone, hive);
            SEntMan.EnsureComponent<CMUHiveQuotaComponent>(hive).QueenLocked = locked;
            if (shrike)
                Server.System<SharedXenoHiveSystem>().SetHive(SEntMan.SpawnEntity("CMXenoShrike", map.GridCoords), hive);

            Server.System<XenoEvolutionSystem>().SetPoints((drone, SEntMan.GetComponent<XenoEvolutionComponent>(drone)), 0);
        });

        await Pair.RunSeconds(5);

        await Server.WaitAssertion(() =>
        {
            config.SetCVar(RMCCVars.RMCEvolutionPointsRequireOvipositorMinutes, oldMinutes);
            Assert.That(SEntMan.GetComponent<XenoEvolutionComponent>(drone).Points > 0, Is.EqualTo(locked));
        });
    }

    [Test]
    public async Task RateListsEverySource()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var hives = Server.System<SharedXenoHiveSystem>();
            var hive = SEntMan.SpawnEntity("CMXenoHive", map.GridCoords);
            var otherHive = SEntMan.SpawnEntity("CMXenoHive", map.GridCoords);
            var drone = SEntMan.SpawnEntity("CMXenoDrone", map.GridCoords);
            hives.SetHive(drone, hive);

            // Two boons for this hive and one for another. On the map, so they go away together with their hives.
            foreach (var owner in new[] { hive, hive, otherHive })
                hives.SetHive(SEntMan.SpawnEntity("RMCHiveBoonEvolution", map.GridCoords), owner);

            var comp = SEntMan.GetComponent<XenoEvolutionComponent>(drone);
            var rate = Server.System<XenoEvolutionSystem>().CMUGetEvolutionRate((drone, comp));

            Assert.That(rate.Sources, Has.Count.EqualTo(1));
            Assert.That(rate.Sources[0].Source.Id, Is.EqualTo("RMCHiveBoonEvolution"));
            Assert.That(rate.Sources[0].Count, Is.EqualTo(2));
            Assert.That(rate.Sources[0].Amount.Float(), Is.EqualTo(1f));
            Assert.That(rate.PerSecond, Is.EqualTo(rate.LackingOvipositor ? FixedPoint2.Zero : rate.Base + rate.Sources[0].Amount));
        });
    }
}
