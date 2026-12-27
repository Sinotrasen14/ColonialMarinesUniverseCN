using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.CMU14.NuclearWar;
using Content.Server.GameTicking.Presets;
using Content.Server._RMC14.Xenonids.JoinXeno;
using Content.Shared._RMC14.Dropship.Weapon;
using Content.Shared._RMC14.TacticalMap;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared.CMU14.Xenomorphs.Hive;
using Content.Shared.CMU14.Xenomorphs.Swarm;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.CMU14.Round;

/// <summary>What Nuclear War mounts, hands out at spawn, and lets the Mohawk's crew see.</summary>
[TestFixture]
public sealed class CMUNuclearLoadoutTest : GameTest
{
    [TestCase("AU14JobGOVFORSquadSergeant", 1)]
    [TestCase("AU14JobGOVFORRadioTelephoneOperator", 1)]
    [TestCase("AU14JobGOVFORRadioTelephoneOperatorUPP", 1)]
    [TestCase("AU14JobGOVFOROfficerIntel", 1)]
    [TestCase("AU14JobGOVFORadvisor", 1)]
    [TestCase("AU14JobGOVFORAuxTech", 1)]
    [TestCase("AU14JobGOVFOROfficerLogistics", 1)]
    [TestCase("AU14JobGOVFORSquadRifleman", 0)]
    [TestCase("AU14JobOPFORSquadSergeant", 0)]
    public async Task SomeJobsStartWithAnAirdropTablet(string job, int tablets)
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var prototypes = Server.ResolveDependency<IPrototypeManager>();
            foreach (var mode in new[] { "CMUNuclearWarRule", "CMUCrashRule" })
            {
                Assert.That(prototypes.Index<EntityPrototype>(mode)
                    .TryComp<CMUNuclearWarRuleComponent>(out var rule, SEntMan.ComponentFactory), Is.True);

                var mob = SEntMan.SpawnEntity("CMMobHuman", map.GridCoords);
                var before = Tablets();
                Server.System<NuclearWarSystem>().GiveStarterTablet(mob, job, rule);
                Assert.That(Tablets() - before, Is.EqualTo(tablets), mode);
            }
        });

        int Tablets() => SEntMan.EntityQuery<MetaDataComponent>(true)
            .Count(meta => meta.EntityPrototype?.ID == "CMUAirdropTabletGovfor");
    }

    [Test]
    public async Task PresetsMountTheRightRules()
    {
        await Server.WaitAssertion(() =>
        {
            var prototypes = Server.ResolveDependency<IPrototypeManager>();
            var nuclear = prototypes.Index<GamePresetPrototype>("NuclearWar").Rules.Select(rule => rule.ToString()).ToList();
            var crash = prototypes.Index<GamePresetPrototype>("Crash").Rules.Select(rule => rule.ToString()).ToList();
            Assert.That(nuclear, Does.Contain("CMUHuggerStripRule"));
            Assert.That(nuclear, Does.Contain("CMUXenoMutationsRule"));
            Assert.That(crash, Does.Contain("CMUHuggerStripRule"));
            Assert.That(crash, Does.Contain("CMUXenoMutationsRule"));
        });
    }

    [Test]
    public async Task HiveBuildingLimitCountsStandingOnes()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            const string tower = "CMUHiveEvolutionTower";
            const int max = 2;
            var war = Server.System<NuclearWarSystem>();
            var hives = Server.System<SharedXenoHiveSystem>();
            var hive = SEntMan.SpawnEntity("CMXenoHive", map.GridCoords);
            var otherHive = SEntMan.SpawnEntity("CMXenoHive", map.GridCoords);
            var first = Build(hive);
            Build(otherHive);
            Assert.That(war.AtBuildLimit(hive, tower, max), Is.False);

            Build(hive);
            Assert.That(war.AtBuildLimit(hive, tower, max), Is.True);

            // Losing one frees its place.
            SEntMan.DeleteEntity(first);
            Assert.That(war.AtBuildLimit(hive, tower, max), Is.False);

            EntityUid Build(EntityUid owner)
            {
                var uid = SEntMan.SpawnEntity(tower, map.GridCoords);
                hives.SetHive(uid, owner);
                return uid;
            }
        });
    }

    [Test]
    public async Task QuotaClosesJoiningButIgnoresMinions()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var hives = Server.System<SharedXenoHiveSystem>();
            var queue = Server.System<LarvaQueueSystem>();
            var hive = SEntMan.SpawnEntity("CMXenoHive", map.GridCoords);
            Spawn();
            Assert.That(queue.CMUAtLimit(hive), Is.False, "no quota");

            var quota = SEntMan.AddComponent<CMUHiveQuotaComponent>(hive);
            quota.XenoSlots = 2;
            SEntMan.AddComponent<CMUSwarmLesserComponent>(Spawn());
            Assert.That(queue.CMUAtLimit(hive), Is.False, "a minion holds no slot");

            var second = Spawn();
            Assert.That(queue.CMUAtLimit(hive), Is.True);

            SEntMan.DeleteEntity(second);
            Assert.That(queue.CMUAtLimit(hive), Is.False);

            EntityUid Spawn()
            {
                var uid = SEntMan.SpawnEntity("CMXenoRunner", map.GridCoords);
                hives.SetHive(uid, hive);
                return uid;
            }
        });
    }

    [Test]
    public async Task MohawkWeaponsConsolesHaveAMap()
    {
        await Server.WaitAssertion(() =>
        {
            var consoles = Server.ResolveDependency<IPrototypeManager>().EnumeratePrototypes<EntityPrototype>()
                .Where(proto => !proto.Abstract && proto.ID.StartsWith("CMUMohawk") &&
                                proto.TryComp<DropshipTerminalWeaponsComponent>(out _, SEntMan.ComponentFactory))
                .ToList();

            Assert.That(consoles, Is.Not.Empty);
            Assert.Multiple(() =>
            {
                foreach (var console in consoles)
                    Assert.That(console.TryComp<TacticalMapComputerComponent>(out _, SEntMan.ComponentFactory), Is.True, console.ID);
            });
        });
    }
}
