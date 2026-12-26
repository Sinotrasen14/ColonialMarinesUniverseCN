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
            Assert.That(comp.Multiplier, Is.EqualTo(0.5f));
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task PointsWithoutAnOvipositor(bool optional)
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
            Server.System<XenoEvolutionSystem>().SetPoints((drone, SEntMan.GetComponent<XenoEvolutionComponent>(drone)), 0);
        });

        await Pair.RunSeconds(5);

        await Server.WaitAssertion(() =>
        {
            config.SetCVar(RMCCVars.RMCEvolutionPointsRequireOvipositorMinutes, oldMinutes);
            var points = SEntMan.GetComponent<XenoEvolutionComponent>(drone).Points.Float();
            if (rule.Valid)
                SEntMan.DeleteEntity(rule);

            // One point a second this early in the round, halved.
            if (optional)
                Assert.That(points, Is.InRange(1.5f, 3.5f));
            else
                Assert.That(points, Is.Zero);
        });
    }
}
