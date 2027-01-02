using System.Reflection;
using Content.IntegrationTests.Fixtures;
using Content.Shared._RMC14.Xenonids.Evolution;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared._RMC14.Xenonids.ManageHive.Boons;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.CMU14.Xenomorphs;

[TestFixture]
public sealed class CMUAdaptabilityBoonTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    [Test]
    public async Task PathogenAdaptabilityBoonDoesNotOfferAberration()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var hives = Server.System<SharedXenoHiveSystem>();
            var hive = SSpawnAtPosition("CMUPathogenHive", map.GridCoords);

            EntityUid SpawnMember(string prototype)
            {
                var uid = SSpawnAtPosition(prototype, map.GridCoords);
                hives.SetHive(uid, hive);
                return uid;
            }

            var haze = SpawnMember("CMU14XenoHaze");
            var healerHaze = SpawnMember("CMU14XenoHazeHealer");
            var sprinter = SpawnMember("CMU14XenoSprinter");

            var boon = SEntMan.SpawnEntity("RMCHiveBoonAdaptability", MapCoordinates.Nullspace);
            hives.SetHive(boon, hive);

            var ev = new HiveBoonActivateAdaptabilityEvent
            {
                Boon = boon,
                Hive = hive,
            };
            SEntMan.EventBus.RaiseEvent(EventSource.Local, ev);

            var hazeEvo = SComp<XenoEvolutionComponent>(haze);
            var healerEvo = SComp<XenoEvolutionComponent>(healerHaze);
            var sprinterEvo = SComp<XenoEvolutionComponent>(sprinter);

            Assert.That(hazeEvo.EvolvesToWithoutPoints, Does.Contain(new EntProtoId("CMU14XenoSprinter")),
                "Pathogen Adaptability should still allow tier-1 castes to swap to normal same-tier Pathogen castes.");
            Assert.That(sprinterEvo.EvolvesToWithoutPoints, Does.Contain(new EntProtoId("CMU14XenoHaze")),
                "Pathogen Adaptability should still allow Sprinters to swap to Haze.");

            Assert.That(hazeEvo.EvolvesToWithoutPoints, Does.Not.Contain(new EntProtoId("CMU14XenoAberration")),
                "Pathogen Adaptability must never allow Haze to evolve into Aberration.");
            Assert.That(healerEvo.EvolvesToWithoutPoints, Does.Not.Contain(new EntProtoId("CMU14XenoAberration")),
                "Pathogen Adaptability must never allow Healer Haze to evolve into Aberration.");
            Assert.That(sprinterEvo.EvolvesToWithoutPoints, Does.Not.Contain(new EntProtoId("CMU14XenoAberration")),
                "Pathogen Adaptability must never allow Sprinter to evolve into Aberration.");

            var evoSystem = Server.System<XenoEvolutionSystem>();
            var canEvolve = typeof(XenoEvolutionSystem).GetMethod("CanEvolvePopup", BindingFlags.NonPublic | BindingFlags.Instance)!;
            var hazeCanBecomeAberration = (bool) canEvolve.Invoke(evoSystem,
                new object[] { new Entity<XenoEvolutionComponent>(haze, hazeEvo), new EntProtoId("CMU14XenoAberration"), false })!;

            Assert.That(hazeCanBecomeAberration, Is.False,
                "Haze must fail evolution validation for CMU14XenoAberration even after Boon of Adaptability.");
        });
    }

    [Test]
    public async Task XenomorphAdaptabilityBoonDoesNotOfferAbominationOrPathogens()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var hives = Server.System<SharedXenoHiveSystem>();
            var hive = SSpawnAtPosition("CMXenoHive", map.GridCoords);

            var drone = SSpawnAtPosition("CMXenoDrone", map.GridCoords);
            hives.SetHive(drone, hive);

            var boon = SEntMan.SpawnEntity("RMCHiveBoonAdaptability", MapCoordinates.Nullspace);
            hives.SetHive(boon, hive);

            var ev = new HiveBoonActivateAdaptabilityEvent
            {
                Boon = boon,
                Hive = hive,
            };
            SEntMan.EventBus.RaiseEvent(EventSource.Local, ev);

            var droneEvo = SComp<XenoEvolutionComponent>(drone);

            Assert.That(droneEvo.EvolvesToWithoutPoints, Does.Contain(new EntProtoId("CMXenoRunner")),
                "Xenomorph Adaptability should still allow tier-1 castes to swap to normal same-tier Xenomorph castes.");
            Assert.That(droneEvo.EvolvesToWithoutPoints, Does.Not.Contain(new EntProtoId("CMUXenoAbomination")),
                "Xenomorph Adaptability must never offer Yautja Abomination.");
            Assert.That(droneEvo.EvolvesToWithoutPoints, Does.Not.Contain(new EntProtoId("CMU14XenoAberration")),
                "Xenomorph Adaptability must never offer Pathogen Aberration.");
            Assert.That(droneEvo.EvolvesToWithoutPoints, Does.Not.Contain(new EntProtoId("CMU14XenoHaze")),
                "Xenomorph Adaptability must never offer Pathogen castes.");
        });
    }
}
