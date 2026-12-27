using Content.IntegrationTests.Fixtures;
using Content.Shared._RMC14.CCVar;
using Content.Shared._RMC14.Xenonids.Evolution;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared.CMU14.Xenonids.Evolution;
using Content.Shared.GameTicking.Components;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.CMU14.Xenonids;

[TestFixture]
public sealed class CMUOvipositorOptionalTest : GameTest
{
    [TestCase("CMUNuclearWarRule")]
    [TestCase("CMUCrashRule")]
    public async Task ModeDoesNotDemandAnOvipositor(string rule)
    {
        await Server.WaitAssertion(() =>
        {
            var prototype = Server.ResolveDependency<IPrototypeManager>().Index<EntityPrototype>(rule);
            Assert.That(prototype.TryComp<CMUOvipositorOptionalRuleComponent>(out var comp, SEntMan.ComponentFactory), Is.True);
            Assert.That(comp.Multiplier, Is.EqualTo(0.2f));
            Assert.That(comp.ShrikeMultiplier, Is.EqualTo(0.5f));
        });
    }

    // One point a second this early in the round, over five seconds.
    [TestCase(false, false, 0f, 0f)]
    [TestCase(false, true, 0f, 0f)]
    [TestCase(true, false, 0.6f, 1.4f)]
    [TestCase(true, true, 1.5f, 3.5f)]
    public async Task PointsWithoutAnOvipositor(bool optional, bool shrike, float min, float max)
    {
        var map = await Pair.CreateTestMap();
        EntityUid drone = default;
        EntityUid rule = default;
        var config = Server.ResolveDependency<IConfigurationManager>();
        var oldMinutes = 0;

        await Server.WaitPost(() =>
        {
            // The ovipositor is needed from the start of the round.
            oldMinutes = config.GetCVar(RMCCVars.RMCEvolutionPointsRequireOvipositorMinutes);
            config.SetCVar(RMCCVars.RMCEvolutionPointsRequireOvipositorMinutes, -1);

            if (optional)
            {
                rule = SEntMan.SpawnEntity(null, MapCoordinates.Nullspace);
                SEntMan.AddComponent<CMUOvipositorOptionalRuleComponent>(rule);
                SEntMan.AddComponent<ActiveGameRuleComponent>(rule);
            }

            var hive = SEntMan.SpawnEntity("CMXenoHive", map.GridCoords);
            drone = SEntMan.SpawnEntity("CMXenoDrone", map.GridCoords);
            Server.System<SharedXenoHiveSystem>().SetHive(drone, hive);
            if (shrike)
                Server.System<SharedXenoHiveSystem>().SetHive(SEntMan.SpawnEntity("CMXenoShrike", map.GridCoords), hive);

            Server.System<XenoEvolutionSystem>().SetPoints((drone, SEntMan.GetComponent<XenoEvolutionComponent>(drone)), 0);
        });

        await Pair.RunSeconds(5);

        await Server.WaitAssertion(() =>
        {
            config.SetCVar(RMCCVars.RMCEvolutionPointsRequireOvipositorMinutes, oldMinutes);
            var gained = SEntMan.GetComponent<XenoEvolutionComponent>(drone).Points;
            var points = gained.Float();
            if (rule.Valid)
                SEntMan.DeleteEntity(rule);

            Assert.That(points, Is.InRange(min, max));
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
            Assert.That(rate.PerSecond, Is.EqualTo((rate.Base + rate.Sources[0].Amount) * rate.Multiplier));
        });
    }
}
