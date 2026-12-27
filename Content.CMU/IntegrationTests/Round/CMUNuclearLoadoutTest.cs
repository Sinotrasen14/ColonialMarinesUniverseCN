using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.CMU14.NuclearWar;
using Content.Server.GameTicking.Presets;
using Content.Shared._RMC14.Dropship.Weapon;
using Content.Shared._RMC14.TacticalMap;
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
            Assert.That(nuclear, Does.Not.Contain("CMUXenoMutationsRule"));
            Assert.That(crash, Does.Contain("CMUHuggerStripRule"));
            Assert.That(crash, Does.Not.Contain("CMUXenoMutationsRule"));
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
