using Content.IntegrationTests.Fixtures;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Clothing.Components;
using Robust.Shared.GameObjects;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;

namespace Content.IntegrationTests.CMU14.BugReports;

[TestFixture]
public sealed class CMUScoutCloakTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    [Test]
    public async Task DelayedArmorRemovalAlsoDropsCloak()
    {
        var map = await Pair.CreateTestMap();
        EntityUid user = default;
        var inventory = Server.System<InventorySystem>();
        await Server.WaitAssertion(() =>
        {
            user = SSpawnAtPosition("CMMobHuman", map.GridCoords);
            var armor = SSpawnAtPosition("RMCArmorM3Scout", map.GridCoords);
            var cloak = SSpawnAtPosition("RMCBackpackScout", map.GridCoords);
            var webbing = SSpawnAtPosition("RMCOuterClothingExternalWebbing", map.GridCoords);
            Assert.That(inventory.TryEquip(user, armor, "outerClothing"), Is.True);
            Assert.That(inventory.TryEquip(user, cloak, "back"), Is.True);
            Assert.That(Server.System<SharedHandsSystem>().TryPickup(user, webbing), Is.True);
            SEntMan.EventBus.RaiseLocalEvent(webbing, new UseInHandEvent(user));
        });
        await RunSeconds(2.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(inventory.TryGetSlotEntity(user, "outerClothing", out _), Is.False);
            Assert.That(inventory.TryGetSlotEntity(user, "back", out _), Is.False);
        });
    }

    [TestCase("RMCBackpackScout", "RMCOuterClothingExternalWebbing")]
    [TestCase("RMCBackpackScoutDS", "CMArmorM3Medium")]
    public async Task QuickEquipRemovesCloakWithArmor(string cloakId, string replacementId)
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var user = SSpawnAtPosition("CMMobHuman", map.GridCoords);
            var armor = SSpawnAtPosition("RMCArmorM3Scout", map.GridCoords);
            var cloak = SSpawnAtPosition(cloakId, map.GridCoords);
            var replacement = SSpawnAtPosition(replacementId, map.GridCoords);
            var inventory = Server.System<InventorySystem>();
            var hands = Server.System<SharedHandsSystem>();
            Assert.That(inventory.TryEquip(user, armor, "outerClothing"), Is.True);
            Assert.That(inventory.TryEquip(user, cloak, "back"), Is.True);
            Assert.That(hands.TryPickup(user, replacement), Is.True);
#pragma warning disable RA0002 // Exercise the single-step quick swap, independent of the armor timer.
            SComp<ClothingComponent>(armor).UnequipDelay = TimeSpan.Zero;
            SComp<ClothingComponent>(replacement).EquipDelay = TimeSpan.Zero;
#pragma warning restore RA0002
            SEntMan.EventBus.RaiseLocalEvent(replacement, new UseInHandEvent(user));
            Assert.That(inventory.TryGetSlotEntity(user, "outerClothing", out var worn), Is.True);
            Assert.That(worn, Is.EqualTo(replacement));
            Assert.That(inventory.TryGetSlotEntity(user, "back", out _), Is.False);
            Assert.That(hands.IsHolding(user, armor), Is.True);
            Assert.That(inventory.TryEquip(user, cloak, "back"), Is.False);
        });
    }
}
