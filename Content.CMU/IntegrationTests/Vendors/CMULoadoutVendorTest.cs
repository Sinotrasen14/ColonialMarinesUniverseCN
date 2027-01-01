using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.CMU14.Vendors.Loadouts;
using Content.Server.Database;
using Content.Shared._RMC14.Vendors;
using Content.Shared.CMU14.Vendors.Loadouts;
using Content.Shared.Inventory;
using Content.Shared.Power;
using Content.Shared.Power.Components;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.UserInterface;
using Robust.Server.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.CMU14.Vendors;

public sealed class CMULoadoutVendorTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    [TestPrototypes]
    private const string Prototypes = """
        - type: entity
          id: CMULoadoutVendorTestFree
          components:
          - type: CMULoadoutVendor
            economy: Free
            categories:
            - CMULoadoutGeneral

        - type: entity
          id: CMULoadoutVendorTestLinked
          components:
          - type: CMULoadoutVendor
            categories:
            - CMULoadoutGeneral

        - type: entity
          id: CMULoadoutVendorTestStock
          components:
          - type: CMAutomatedVendor
            sections:
            - name: Gear
              entries:
              - id: CMBootsBlack
                amount: 1
              - id: CMHandsBlackMarine
                amount: 0
        """;

    private static (int, int)? Counts(CMULoadoutStock? stock)
    {
        return stock == null ? null : (stock.Available, stock.Total);
    }

    [Test]
    public void SavedLoadoutsKeepTheirFaction()
    {
        var list = new CMUSavedLoadoutList();
        list.Loadouts.Add(new CMUSavedLoadout { Category = "CMULoadoutGeneral", Name = "Sniper", Faction = "UPP" });
        list.Loadouts.Add(new CMUSavedLoadout { Category = "CMULoadoutGeneral", Name = "Legacy" });

        var copy = CMULoadoutStorageSystem.Deserialize(CMULoadoutStorageSystem.Serialize(list));
        var upp = copy.Loadouts.Single(l => l.Name == "Sniper");
        var legacy = copy.Loadouts.Single(l => l.Name == "Legacy");
        Assert.Multiple(() =>
        {
            Assert.That(upp.Faction, Is.EqualTo("UPP"));
            Assert.That(legacy.Faction, Is.Null);
        });

        var msg = new CMULoadoutVendorListMsg(true, new List<CMULoadoutSummary>(), new List<string>(), TimeSpan.Zero, -1, "USCM");
        Assert.That(msg.IsNative("UPP"), Is.False);
        Assert.That(msg.IsNative("uscm"), Is.True);
        Assert.That(msg.IsNative(null), Is.True, "saved before platoons were recorded");
    }

    /// <summary>Names stay inside the limit with a space at the end of it, and never keep half an emoji.</summary>
    [Test]
    public void NamesAreCutCleanly()
    {
        var fits = new string('a', CMULoadoutSlots.MaxNameLength - 1);
        Assert.Multiple(() =>
        {
            Assert.That(CMULoadoutVendorSystem.SanitizeName(fits + " bb"), Is.EqualTo(fits));
            Assert.That(CMULoadoutVendorSystem.SanitizeName(fits + "\U0001F600"), Is.EqualTo(fits));
            Assert.That(CMULoadoutVendorSystem.SanitizeName("  two \n  words "), Is.EqualTo("two words"));
            Assert.That(CMULoadoutVendorSystem.SanitizeName("two\nwords\there\0"), Is.EqualTo("two words here"));
        });
    }

    [Test]
    public async Task FactionComesFromTheMarine()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var marine = SEntMan.SpawnAtPosition(null, map.GridCoords);
            SEntMan.EnsureComponent<Content.Shared._RMC14.Marines.MarineComponent>(marine).Faction = "govfor";
            Assert.That(SEntMan.System<CMULoadoutAccessSystem>().GetFaction(marine), Is.EqualTo("GOVFOR"));
        });
    }

    [Test]
    public void SavedLoadoutsRoundTripThroughStorage()
    {
        var list = new CMUSavedLoadoutList();
        list.Loadouts.Add(new CMUSavedLoadout
        {
            Category = "CMULoadoutGeneral",
            Name = "Breacher",
            Slots =
            {
                ["back"] = new CMULoadoutItem
                {
                    Proto = "CMBackpackMarine",
                    Contents = new List<CMULoadoutItem>
                    {
                        new() { Proto = "CMCrowbar", Container = "storagebase", X = 1, Y = 2, Dir = 2 },
                    },
                },
                ["shoes"] = new CMULoadoutItem { Proto = "CMBootsBlack" },
            },
        });

        var copy = CMULoadoutStorageSystem.Deserialize(CMULoadoutStorageSystem.Serialize(list));
        Assert.That(copy.Loadouts, Has.Count.EqualTo(1));
        var loadout = copy.Loadouts[0];
        Assert.Multiple(() =>
        {
            Assert.That(loadout.Name, Is.EqualTo("Breacher"));
            Assert.That(loadout.Category, Is.EqualTo("CMULoadoutGeneral"));
            Assert.That(loadout.CountItems(), Is.EqualTo(3));
            var crowbar = loadout.Slots["back"].Contents!.Single();
            Assert.That(crowbar.Proto, Is.EqualTo("CMCrowbar"));
            Assert.That(crowbar.Container, Is.EqualTo("storagebase"));
            Assert.That((crowbar.X, crowbar.Y, crowbar.Dir), Is.EqualTo((1, 2, (byte) 2)));
            Assert.That(loadout.Slots["shoes"].Contents, Is.Null);
        });

        Assert.That(CMULoadoutStorageSystem.Deserialize(null).Loadouts, Is.Empty);
        // Corrupt data must fail the load (and never be saved over), not read as an empty list.
        var data = CMULoadoutStorageSystem.Serialize(list);
        Assert.Multiple(() =>
        {
            Assert.That(() => CMULoadoutStorageSystem.Deserialize(System.Text.Encoding.UTF8.GetBytes("not compressed")), Throws.Exception);
            Assert.That(() => CMULoadoutStorageSystem.Deserialize(data[..^8]), Throws.Exception, "cut off");
            Assert.That(() => CMULoadoutStorageSystem.Deserialize(Array.Empty<byte>()), Throws.Exception);
        });
    }

    [Test]
    public async Task CapturedLoadoutIsRebuiltForFree()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var inventory = Server.System<InventorySystem>();
            var storage = Server.System<SharedStorageSystem>();
            var builder = Server.System<CMULoadoutBuilderSystem>();

            var human = SEntMan.SpawnAtPosition("CMMobHuman", map.GridCoords);
            var vendor = SEntMan.SpawnAtPosition("CMULoadoutVendorTestFree", map.GridCoords);
            var boots = SEntMan.SpawnAtPosition("CMBootsBlack", map.GridCoords);
            var backpack = SEntMan.SpawnAtPosition("CMBackpackMarine", map.GridCoords);
            var crowbar = SEntMan.SpawnAtPosition("CMCrowbar", map.GridCoords);

            Assert.That(inventory.TryEquip(human, boots, "shoes", silent: true, force: true), Is.True);
            Assert.That(inventory.TryEquip(human, backpack, "back", silent: true, force: true), Is.True);
            Assert.That(storage.Insert(backpack, crowbar, out _, playSound: false), Is.True);

            var loadout = new CMUSavedLoadout
            {
                Category = "CMULoadoutGeneral",
                Name = "Test",
                Slots = builder.Capture(human),
            };

            Assert.That(loadout.Slots.Keys, Is.EquivalentTo(new[] { "shoes", "back" }));
            Assert.That(loadout.Slots["back"].Contents?.Select(c => c.Proto), Has.Member("CMCrowbar"));

            SEntMan.DeleteEntity(boots);
            SEntMan.DeleteEntity(backpack);

            var result = builder.Print(human, vendor, loadout, SComp<CMULoadoutVendorComponent>(vendor));
            Assert.That(result.Unavailable, Is.Empty);
            Assert.That(result.Invalid, Is.Empty);

            // Nothing is put on: it is all in the case, the backpack already packed.
            Assert.That(inventory.TryGetSlotEntity(human, "shoes", out _), Is.False);
            Assert.That(inventory.TryGetSlotEntity(human, "back", out _), Is.False);
            Assert.That(result.Kit, Is.Not.Null);
            var packed = SComp<StorageComponent>(result.Kit!.Value).Container.ContainedEntities;
            Assert.That(packed.Select(Prototype), Is.EquivalentTo(new[] { "CMBootsBlack", "CMBackpackMarine" }));

            var newBackpack = packed.Single(i => Prototype(i) == "CMBackpackMarine");
            var contents = SComp<StorageComponent>(newBackpack).Container.ContainedEntities;
            Assert.That(contents.Select(Prototype), Has.Member("CMCrowbar"));
        });
    }

    /// <summary>
    ///     Every bag, rig and pouch a loadout can hold goes in the case, however many there are and however
    ///     big the items it takes, and nothing can be put back.
    /// </summary>
    [Test]
    public async Task EveryWornStorageFitsInTheKitCase()
    {
        var map = await Pair.CreateTestMap();
        var kit = EntityUid.Invalid;
        var loose = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            var factory = Server.ResolveDependency<IComponentFactory>();
            var items = new List<EntityUid>();
            foreach (var proto in SProtoMan.EnumeratePrototypes<EntityPrototype>())
            {
                if (proto.Abstract || (!proto.ID.StartsWith("CMU") && !proto.ID.StartsWith("RMC") && !proto.ID.StartsWith("CM") && !proto.ID.StartsWith("AU14")) ||
                    !proto.TryGetComponent(out StorageComponent? _, factory) ||
                    !proto.TryGetComponent(out Content.Shared.Clothing.Components.ClothingComponent? _, factory))
                {
                    continue;
                }

                items.Add(SEntMan.SpawnAtPosition(proto.ID, map.GridCoords));
            }

            Assert.That(items, Has.Count.GreaterThan(50));
            var packed = Server.System<CMULoadoutBuilderSystem>().PackCase(map.GridCoords, "Bags", "Reyes", items);
            Assert.That(packed, Is.Not.Null);
            kit = packed!.Value;
            var inside = SComp<StorageComponent>(kit).Container.ContainedEntities;
            Assert.That(items.Except(inside).Select(Prototype), Is.Empty, "left out of the case");
            loose = SEntMan.SpawnAtPosition("CMCrowbar", map.GridCoords);
        });

        await Pair.RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.System<SharedStorageSystem>().Insert(kit, loose, out _, playSound: false), Is.False, "the case took something back");
            SEntMan.DeleteEntity(kit);
        });
    }

    [Test]
    public async Task LinkedLoadoutBuysFromStockAndReportsShortfall()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var builder = Server.System<CMULoadoutBuilderSystem>();

            var human = SEntMan.SpawnAtPosition("CMMobHuman", map.GridCoords);
            var vendor = SEntMan.SpawnAtPosition("CMULoadoutVendorTestLinked", map.GridCoords);
            var stock = SEntMan.SpawnAtPosition("CMULoadoutVendorTestStock", map.GridCoords);

            var loadout = new CMUSavedLoadout
            {
                Category = "CMULoadoutGeneral",
                Name = "Test",
                Slots =
                {
                    ["shoes"] = new CMULoadoutItem { Proto = "CMBootsBlack" },
                    ["gloves"] = new CMULoadoutItem { Proto = "CMHandsBlackMarine" },
                    ["head"] = new CMULoadoutItem { Proto = "CMULoadoutVendorTestDoesNotExist" },
                },
            };

            // The estimate buys nothing, and sets aside what it counted: one pair of boots in stock covers one.
            var vendorComp = SComp<CMULoadoutVendorComponent>(vendor);
            Assert.That(Counts(builder.Estimate(human, vendor, loadout, vendorComp)), Is.EqualTo((1, 3)));
            var twoBoots = new CMUSavedLoadout
            {
                Category = "CMULoadoutGeneral",
                Name = "Two boots",
                Slots =
                {
                    ["shoes"] = new CMULoadoutItem { Proto = "CMBootsBlack" },
                    ["pocket1"] = new CMULoadoutItem { Proto = "CMBootsBlack" },
                },
            };
            Assert.That(Counts(builder.Estimate(human, vendor, twoBoots, vendorComp)), Is.EqualTo((1, 2)));
            Assert.That(SComp<CMAutomatedVendorComponent>(stock).Sections.Single().Entries.Single(e => e.Id == "CMBootsBlack").Amount,
                Is.EqualTo(1), "estimating took nothing from stock");

            var result = builder.Print(human, vendor, loadout, vendorComp);
            Assert.Multiple(() =>
            {
                Assert.That(result.Bought, Is.EqualTo(1));
                Assert.That(result.Unavailable, Is.EquivalentTo(new[] { "CMHandsBlackMarine" }));
                Assert.That(result.Invalid, Is.EquivalentTo(new[] { "CMULoadoutVendorTestDoesNotExist" }));
                Assert.That(SComp<StorageComponent>(result.Kit!.Value).Container.ContainedEntities.Select(Prototype), Is.EqualTo(new[] { "CMBootsBlack" }));
            });

            var entries = SComp<CMAutomatedVendorComponent>(stock).Sections.Single().Entries;
            Assert.That(entries.Single(e => e.Id == "CMBootsBlack").Amount, Is.EqualTo(0), "the boots came out of the vendor's stock");

            // Nothing left: the estimate says so, and a second loadout gets nothing.
            Assert.That(Counts(builder.Estimate(human, vendor, loadout, vendorComp)), Is.EqualTo((0, 3)));
            var again = builder.Print(human, vendor, loadout, vendorComp);
            Assert.That(again.Bought, Is.EqualTo(0));
            Assert.That(again.Kit, Is.Null, "an empty case was printed");
        });
    }

    [Test]
    public async Task SavedLoadoutsPersistInTheDatabase()
    {
        var db = Server.ResolveDependency<IServerDbManager>();
        var player = Guid.NewGuid();

        Assert.That(await db.GetCmuSavedLoadoutsAsync(player), Is.Null);

        await db.SetCmuSavedLoadoutsAsync(player, new byte[] { 1, 0, 255 }, 1);
        Assert.That(await db.GetCmuSavedLoadoutsAsync(player), Is.EqualTo(new byte[] { 1, 0, 255 }));

        await db.SetCmuSavedLoadoutsAsync(player, new byte[] { 2 }, 2);
        Assert.That(await db.GetCmuSavedLoadoutsAsync(player), Is.EqualTo(new byte[] { 2 }));

        // Another server sharing the database wrote these after this one failed to.
        await db.SetCmuSavedLoadoutsAsync(player, new byte[] { 1 }, 1);
        Assert.That(await db.GetCmuSavedLoadoutsAsync(player), Is.EqualTo(new byte[] { 2 }), "an older save replaced a newer one");
        await db.SetCmuSavedLoadoutsAsync(player, new byte[] { 3 }, 2);
        Assert.That(await db.GetCmuSavedLoadoutsAsync(player), Is.EqualTo(new byte[] { 3 }), "two changes in one second");
    }

    [Test]
    public void VendorPrototypesUseKnownCategories()
    {
        foreach (var proto in SProtoMan.EnumeratePrototypes<EntityPrototype>())
        {
            if (proto.TryGetComponent(out CMULoadoutVendorComponent? loadout, Server.ResolveDependency<IComponentFactory>()))
            {
                Assert.That(loadout.Categories, Is.Not.Empty, proto.ID);
                foreach (var category in loadout.Categories)
                    Assert.That(SProtoMan.HasIndex(category), Is.True, $"{proto.ID}: {category}");
            }
        }
    }

    [Test]
    public void LoadoutMarkersSpawnEachSidesVendor()
    {
        var factory = Server.ResolveDependency<IComponentFactory>();
        var markers = new[]
        {
            "CMUVMarkerShipLoadoutVendor", "CMUVMarkerGovforLoadoutVendor", "CMUVMarkerOpforLoadoutVendor",
        };

        foreach (var id in markers)
        {
            Assert.That(SProtoMan.TryIndex<EntityPrototype>(id, out var marker), Is.True, id);
            Assert.That(marker!.TryComp(out Content.Server.CMU14.VendorMarker.VendorMarkerComponent? comp, factory), Is.True, id);
            Assert.That(comp!.Class, Is.EqualTo(Content.Shared.CMU14.util.PlatoonMarkerClass.LoadoutVendor), id);
        }

        // The markers spawn these by side, whichever platoon holds it.
        foreach (var vendor in new[] { "CMULoadoutVendorGOVFOR", "CMULoadoutVendorOPFOR" })
        {
            Assert.That(SProtoMan.HasIndex<EntityPrototype>(vendor), Is.True, vendor);
        }
    }

    [Test]
    public async Task EveryVendorSpawns()
    {
        var map = await Pair.CreateTestMap();
        var spawned = new List<EntityUid>();
        await Server.WaitPost(() =>
        {
            var factory = Server.ResolveDependency<IComponentFactory>();
            foreach (var proto in SProtoMan.EnumeratePrototypes<EntityPrototype>())
            {
                if (proto.Abstract || Pair.IsTestPrototype(proto))
                    continue;

                if (proto.TryGetComponent(out CMULoadoutVendorComponent? _, factory))
                    spawned.Add(SEntMan.SpawnAtPosition(proto.ID, map.GridCoords));
            }
        });

        await Pair.RunTicksSync(5);
        Assert.That(spawned, Has.Count.GreaterThanOrEqualTo(4));

        await Server.WaitPost(() =>
        {
            foreach (var uid in spawned)
            {
                SEntMan.DeleteEntity(uid);
            }
        });
    }

    /// <summary>The loadout vendor needs power, unless it is the free one.</summary>
    [Test]
    public async Task VendorsNeedPower()
    {
        var map = await Pair.CreateTestMap();
        var vendor = EntityUid.Invalid;
        var free = EntityUid.Invalid;
        await Server.WaitPost(() =>
        {
            vendor = SEntMan.SpawnAtPosition("CMULoadoutVendorGOVFOR", map.GridCoords);
            free = SEntMan.SpawnAtPosition("CMULoadoutVendorGeneralFree", map.GridCoords);
        });
        await Pair.RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            var human = SEntMan.SpawnAtPosition("CMMobHuman", map.GridCoords);

            // There is no power on the test map. The free one runs without it.
            Assert.That(State(vendor), Is.EqualTo(CMULoadoutVendorState.Off));
            Assert.That(CanOpen(human), Is.False);
            Assert.That(State(free), Is.EqualTo(CMULoadoutVendorState.On));
        });

        CMULoadoutVendorState State(EntityUid uid)
        {
            Assert.That(Server.System<AppearanceSystem>().TryGetData(uid, CMULoadoutVendorVisuals.State, out CMULoadoutVendorState state), Is.True);
            return state;
        }

        bool CanOpen(EntityUid user)
        {
            var attempt = new ActivatableUIOpenAttemptEvent(user, true);
            SEntMan.EventBus.RaiseLocalEvent(vendor, attempt);
            return !attempt.Cancelled;
        }
    }

    private string? Prototype(EntityUid uid)
    {
        return SEntMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID;
    }
}
