using Content.IntegrationTests.Fixtures;
using Content.Server.CMU14.CriminalRecords;
using Content.Shared._RMC14.Marines.Skills.Pamphlets;
using Content.Shared._RMC14.Weapons.Ranged.Whitelist;
using Content.Shared.Construction.Prototypes;
using Content.Shared.Interaction.Events;
using Robust.Shared.Containers;
using Content.Shared.Sticky.Components;
using Content.Shared.Whitelist;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.CMU14.BugReports;

[TestFixture]
public sealed class CMUInboxRestrictionsTest : GameTest
{
    [Test]
    public async Task ConstructedApcRequiresBatteryRemovalBeforeDismantling()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var apc = SEntMan.SpawnEntity("CMApcConstructed", map.GridCoords);
            var conditions = SProtoMan.Index<ConstructionGraphPrototype>("CMApc").Nodes["apc"].Edges.Single().Conditions;
            var containers = SEntMan.System<SharedContainerSystem>();
            var slot = containers.GetContainer(apc, "rmc_apc_power_cell");
            var cell = slot.ContainedEntities.Single();
            Assert.That(conditions.All(c => c.Condition(apc, SEntMan)), Is.False);
            Assert.That(containers.Remove(cell, slot), Is.True);
            Assert.That(conditions.All(c => c.Condition(apc, SEntMan)), Is.True);
        });
    }

    [Test]
    public async Task FirearmRegistryIncludesDirectAndOverflowDeliveries()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var registry = SEntMan.System<CMUFirearmRegistrySystem>();
            var item = SEntMan.SpawnEntity("CMUWeaponShotgunOlympiets", map.GridCoords);
            Assert.That(registry.FindGuns(item).Select(gun => gun.Owner), Does.Contain(item));
            var crate = SEntMan.SpawnEntity("CrateGenericSteel", map.GridCoords);
            SEntMan.System<SharedTransformSystem>().SetParent(item, crate);
            Assert.That(registry.FindGuns(crate).Select(gun => gun.Owner), Is.EquivalentTo(new[] { item }));
        });
    }

    [Test]
    public async Task SniperCannotConsumeSpotterPamphlet()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var user = SEntMan.SpawnEntity("CMMobHuman", map.GridCoords);
            var pamphlet = SEntMan.SpawnEntity("CMPamphletSpotter", map.GridCoords);
            var restrictions = SEntMan.GetComponent<SkillPamphletComponent>(pamphlet).Blacklist;
            var lists = SEntMan.System<EntityWhitelistSystem>();
            Assert.That(lists.IsWhitelistPass(restrictions, user), Is.False);
            SEntMan.EnsureComponent<SniperWhitelistComponent>(user);
            Assert.That(lists.IsWhitelistPass(restrictions, user), Is.True);
            SEntMan.EventBus.RaiseLocalEvent(pamphlet, new UseInHandEvent(user));
            Assert.That(SEntMan.HasComponent<UsedSkillPamphletComponent>(user), Is.False);
        });
    }

    [TestCase("RUMCConcreteWall")]
    [TestCase("RUMCReinforcedConcreteWall")]
    public async Task ConcreteAcceptsBreachingCharges(string wallId)
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var wall = SEntMan.SpawnEntity(wallId, map.GridCoords);
            foreach (var id in new[] { "RMCExplosiveBreachingCharge", "RMCExplosivePlastic" })
            {
                var charge = SEntMan.SpawnEntity(id, map.GridCoords);
                var whitelist = SEntMan.GetComponent<StickyComponent>(charge).Whitelist;
                Assert.That(SEntMan.System<EntityWhitelistSystem>().IsWhitelistPass(whitelist, wall), Is.True, id);
            }
        });
    }
}
