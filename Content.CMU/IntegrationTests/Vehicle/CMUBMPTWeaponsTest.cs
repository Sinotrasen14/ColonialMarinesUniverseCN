using Content.IntegrationTests.Fixtures;
using Content.Shared._RMC14.Vehicle;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.CMU14.Vehicle;

[TestFixture]
public sealed class CMUBMPTWeaponsTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    [TestCase("CMUVehicleBMPT")]
    [TestCase("CMUVehicleBMPTCMUPaint")]
    public async Task CarriesThreeWeaponsThatOnlyComeOutWhenDestroyed(string prototype)
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var slots = Server.System<ItemSlotsSystem>();
            var tank = SEntMan.SpawnEntity(prototype, map.GridCoords);
            var user = SEntMan.SpawnEntity("CMMobHuman", map.GridCoords);
            Assert.That(slots.TryGetSlot(tank, "primary", out var primary), Is.True);
            var turret = primary!.Item!.Value;

            foreach (var (id, weapon) in new[]
                     {
                         ("turret-cannon", "CMUVehicleBMPTCannon"),
                         ("turret-launcher", "CMUVehicleBMPTCupola"),
                         ("turret-missiles", "CMUVehicleBMPTHJ35TLauncher"),
                     })
            {
                Assert.That(slots.TryGetSlot(turret, id, out var slot), Is.True, id);
                var item = slot!.Item;
                Assert.That(item, Is.Not.Null, id);
                Assert.That(SEntMan.GetComponent<MetaDataComponent>(item!.Value).EntityPrototype!.ID, Is.EqualTo(weapon));

                string RemovalError()
                {
                    var message = new HardpointRemoveMessage(VehicleTurretSlotIds.Compose("primary", id))
                    {
                        Actor = user,
                        UiKey = HardpointUiKey.Key,
                    };
                    SEntMan.EventBus.RaiseLocalEvent(tank, message);
                    return SEntMan.GetComponent<HardpointStateComponent>(tank).LastUiError;
                }

                var builtIn = Loc.GetString("cmu-hardpoint-built-in", ("item", item.Value));
                Assert.That(RemovalError(), Is.EqualTo(builtIn), id);
                SEntMan.GetComponent<HardpointIntegrityComponent>(item.Value).Integrity = 0;
                Assert.That(RemovalError(), Is.Not.EqualTo(builtIn), $"{id} stays locked after it was destroyed");
                Assert.That(slot.Item, Is.EqualTo(item), "Removal needs a power loader.");
            }

            slots.TryGetSlot(turret, "turret-missiles", out var missiles);
            Assert.That(SEntMan.GetComponent<BallisticAmmoProviderComponent>(missiles!.Item!.Value).Capacity, Is.EqualTo(3));
        });
    }
}
