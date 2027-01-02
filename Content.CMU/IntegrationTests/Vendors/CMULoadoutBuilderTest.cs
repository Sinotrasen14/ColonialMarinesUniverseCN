using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.CMU14.Vendors.Loadouts;
using Content.Shared._RMC14.UniformAccessories;
using Content.Shared._RMC14.Vendors;
using Content.Shared.CMU14.Marines.Roles.Ranks;
using Content.Shared.CMU14.Vendors.Loadouts;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.CMU14.Vendors;

/// <summary>
///     What a kit is estimated and printed as: closest matches and chosen replacements for what isn't stocked, topping up,
///     and chevrons, patches and rounds.
/// </summary>
public sealed class CMULoadoutBuilderTest : GameTest
{
    private const string Accessories = "rmc_uniform_accessories";

    [TestPrototypes]
    private const string Prototypes = """
        - type: entity
          id: CMULoadoutBuilderTestVendor
          components:
          - type: Transform
          - type: CMULoadoutVendor
            requireOwnId: false
            categories:
            - CMULoadoutGeneral

        - type: entity
          id: CMULoadoutMatchTestStock
          components:
          - type: Transform
          - type: CMAutomatedVendor
            sections:
            - name: Stock
              entries:
              - id: RuMCUPPNavalInfantrySatchel
              - id: RuMCUPPNavalInfantryBackpack
              - id: RMCBootsSPPBlackFilled
              - id: AU14UPPNavalInfantryHelmet
                amount: 1
              - id: CMHandsBlackMarine
                amount: 0
              - id: RMCHandsBlack
              - id: CMM11Knife
              - id: RMCWeaponRifleM54C
              - id: CMCrowbar

        - type: entity
          id: CMULoadoutEarTestStock
          components:
          - type: Transform
          - type: CMAutomatedVendor
            sections:
            - name: Stock
              entries:
              - id: CMHeadsetEngineer
              - id: CMScrewdriver
              - id: RMCM5CameraGear

        - type: entity
          id: CMULoadoutMatchTestArmory
          components:
          - type: Transform
          - type: CMAutomatedVendor
            sections:
            - name: Stock
              entries:
              - id: RMCWeaponRifleM54C
                amount: 1
              - id: RMCWeaponShotgunM3717
              - id: RMCWeaponPistolM77
              - id: CMMagazineRifleM54C
              - id: CMMagazineRifleM54CAP
              - id: RMCAttachmentSuppressor
              - id: CMBackpackMarine

        - type: entity
          id: CMULoadoutMatchTestParts
          components:
          - type: Transform
          - type: CMAutomatedVendor
            sections:
            - name: Stock
              entries:
              - id: RMCWeaponRifleM54C
              - id: CMMagazineRifleM54C
              - id: CMMagazineRifleM54CAP
              - id: CMMagazineRifleM54CExt
              - id: CMMagazineSMGM63
              - id: RMCAttachmentSuppressor
              - id: RMCAttachmentLaserSight
              - id: AU14AttachmentTwoPointSling
              - id: CMBackpackMarine

        - type: entity
          id: CMULoadoutCaseTestStock
          components:
          - type: Transform
          - type: CMAutomatedVendor
            sections:
            - name: Stock
              choices: { CMUPrimaryWeapon: 1 }
              entries:
              - id: RuMCGunAK4047Case

        - type: entity
          id: CMULoadoutTopUpTestStock
          components:
          - type: Transform
          - type: CMAutomatedVendor
            sections:
            - name: Stock
              entries:
              - id: CMBackpackMarine
              - id: CMBootsBlack
              - id: CMHandsBlackMarine
                amount: 0
              - id: CMCrowbar
                points: 10
              - id: RMCWeaponRifleM54C
            - name: Helmet
              choices: { CMHelmet: 1 }
              entries:
              - id: ArmorHelmetM10
            - name: Restricted
              jobs:
              - AU14JobGOVFORPlatCo
              entries:
              - id: CMM11Knife

        - type: entity
          id: CMULoadoutBottleTestStock
          components:
          - type: Transform
          - type: CMAutomatedVendor
            sections:
            - name: Stock
              entries:
              - id: CMBackpackMarine
              - id: CMPillCanisterKelotane
              - id: CMPacketPillsTricordrazine
              - id: AU14PacketPillsTramadol
              - id: RMCPouchFlareFilled
              - id: CMPackFlare
              - id: CMMRE
              - id: CMWebbingSurgicalGreen

        - type: entity
          id: CMULoadoutAccessoryTestUniforms
          components:
          - type: Transform
          - type: CMAutomatedVendor
            sections:
            - name: Uniforms
              entries:
              - id: AU14FatiguesDesertRMC

        - type: entity
          id: CMULoadoutAccessoryTestPatches
          components:
          - type: Transform
          - type: CMAutomatedVendor
            sections:
            - name: Stock
              entries:
              - id: JumpsuitMarine
              - id: AU14RMCPatch
              - id: AU14TWEPatch
        """;

    private (EntityUid Human, EntityUid Vendor, CMULoadoutVendorComponent Comp) Setup(EntityCoordinates coordinates, string stock)
    {
        var human = SEntMan.SpawnAtPosition("CMMobHuman", coordinates);
        var vendor = SEntMan.SpawnAtPosition("CMULoadoutBuilderTestVendor", coordinates);
        SEntMan.SpawnAtPosition(stock, coordinates);
        return (human, vendor, SEntMan.GetComponent<CMULoadoutVendorComponent>(vendor));
    }

    [Test]
    public async Task OtherPlatoonsGearIsSwappedForTheClosestMatch()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var builder = Server.System<CMULoadoutBuilderSystem>();
            var (human, vendor, comp) = Setup(map.GridCoords, "CMULoadoutMatchTestStock");

            var loadout = new CMUSavedLoadout
            {
                Category = "CMULoadoutSquadRifleman",
                Name = "Test",
                Faction = "USCM",
                Slots =
                {
                    ["back"] = new CMULoadoutItem
                    {
                        Proto = "CMBackpackMarine",
                        Contents = new List<CMULoadoutItem> { new() { Proto = "CMCrowbar", Container = "storagebase" } },
                    },
                    ["shoes"] = new CMULoadoutItem { Proto = "CMBootsBlackFilled" },
                    ["head"] = new CMULoadoutItem { Proto = "AU14CamoM10Helmet" },
                    ["gloves"] = new CMULoadoutItem { Proto = "CMHandsBlackMarine" },
                    ["pocket1"] = new CMULoadoutItem { Proto = "RMCM5Bayonet" },
                    ["suitstorage"] = new CMULoadoutItem { Proto = "RMCWeaponRifleL42A" },
                },
            };

            var swaps = new Dictionary<string, string>
            {
                ["CMBackpackMarine"] = "RuMCUPPNavalInfantryBackpack",
                ["CMBootsBlackFilled"] = "RMCBootsSPPBlackFilled",
                ["AU14CamoM10Helmet"] = "AU14UPPNavalInfantryHelmet",
            };

            // Weapons are never swapped unasked, nor what is stocked here but has run out.
            var missing = new[] { "CMHandsBlackMarine", "RMCM5Bayonet", "RMCWeaponRifleL42A" };

            var stock = builder.Estimate(human, vendor, loadout, comp)!;
            Assert.That(stock.Swaps.Where(s => s.Value.Issued != null).ToDictionary(s => s.Key, s => s.Value.Issued), Is.EquivalentTo(swaps));
            Assert.That(stock.Swaps["RMCWeaponRifleL42A"].Options, Is.EqualTo(new[] { "RMCWeaponRifleM54C" }));

            var result = builder.Print(human, vendor, loadout, comp);
            Assert.Multiple(() =>
            {
                Assert.That(result.Swapped.ToDictionary(s => s.Wanted, s => s.Issued), Is.EquivalentTo(swaps));
                Assert.That(result.Unavailable, Is.SupersetOf(missing));
            });

            var packed = SEntMan.GetComponent<StorageComponent>(result.Kit!.Value).Container.ContainedEntities;
            Assert.That(packed.Select(Prototype), Is.EquivalentTo(swaps.Values));
            var pack = packed.Single(i => Prototype(i) == "RuMCUPPNavalInfantryBackpack");
            Assert.That(SEntMan.GetComponent<StorageComponent>(pack).Container.ContainedEntities.Select(Prototype), Is.EqualTo(new[] { "CMCrowbar" }));
        });
    }

    [TestCase("ears", "ears2")]
    [TestCase("ears2", "ears")]
    public async Task EitherEarIsSavedWithoutItsHeadset(string worn, string headset)
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var builder = Server.System<CMULoadoutBuilderSystem>();
            var inventory = Server.System<InventorySystem>();
            var (human, vendor, comp) = Setup(map.GridCoords, "CMULoadoutEarTestStock");
            Assert.That(inventory.TryEquip(human, SEntMan.SpawnAtPosition("RMCM5CameraGear", map.GridCoords), worn, silent: true), Is.True);
            Assert.That(inventory.TryEquip(human, SEntMan.SpawnAtPosition("CMHeadsetEngineer", map.GridCoords), headset, silent: true), Is.True);

            var loadout = new CMUSavedLoadout { Name = "Test", Slots = builder.Capture(human) };
            Assert.That(loadout.Slots.Select(s => (s.Key, s.Value.Proto)), Is.EqualTo(new[] { (worn, "RMCM5CameraGear") }));

            var result = builder.Print(human, vendor, loadout, comp);
            Assert.That(result.Unavailable, Is.Empty);
            var packed = SEntMan.GetComponent<StorageComponent>(result.Kit!.Value).Container.ContainedEntities;
            Assert.That(packed.Select(i => Prototype(i)), Is.EqualTo(new[] { "RMCM5CameraGear" }));

            // It is already worn, and the headset beside it is not asked for.
            Assert.That(builder.Print(human, vendor, loadout, comp, topUp: true).Complete, Is.True);

            // Another faction's becomes the one stocked, and a headset is never offered for it.
            var other = new CMUSavedLoadout { Slots = { [worn] = new CMULoadoutItem { Proto = "RMCCameraGearPMC" } } };
            var swap = builder.Estimate(human, vendor, other, comp)!.Swaps["RMCCameraGearPMC"];
            Assert.That(swap.Issued, Is.EqualTo("RMCM5CameraGear"));
            Assert.That(swap.Options, Is.EqualTo(new[] { "RMCM5CameraGear" }));
        });
    }

    [Test]
    public async Task PlayersChooseReplacements()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            const string wanted = "CMBackpackMarine";
            const string closest = "RuMCUPPNavalInfantryBackpack";
            const string satchel = "RuMCUPPNavalInfantrySatchel";
            var builder = Server.System<CMULoadoutBuilderSystem>();
            var (human, vendor, comp) = Setup(map.GridCoords, "CMULoadoutMatchTestStock");
            var loadout = new CMUSavedLoadout { Slots = { ["back"] = new CMULoadoutItem { Proto = wanted } } };
            var saved = new CMUSavedLoadoutList { Loadouts = { loadout } };

            CMULoadoutSwap Swap() => builder.Estimate(human, vendor, loadout, comp, saved.Replacements)!.Swaps[wanted];
            bool Choose(string item, string? issued) => builder.TrySetReplacement(human, vendor, comp, saved, item, issued);

            Assert.That(Swap().Options, Is.EquivalentTo(new[] { closest, satchel }));
            Assert.That((Swap().Issued, Swap().Chosen), Is.EqualTo((closest, false)));

            // Another platoon's choice, not stocked here, stays beside the one made here.
            saved.Replacements = new Dictionary<string, List<string>> { [wanted] = new() { "CMSatchelMarine" } };
            Assert.That(Choose(wanted, satchel), Is.True);
            Assert.That(saved.Replacements[wanted], Is.EqualTo(new[] { satchel, "CMSatchelMarine" }));
            Assert.That((Swap().Issued, Swap().Chosen), Is.EqualTo((satchel, true)));

            // It is kept between rounds and used when printing.
            saved = CMULoadoutStorageSystem.Deserialize(CMULoadoutStorageSystem.Serialize(saved));
            var result = builder.Print(human, vendor, loadout, comp, saved.Replacements);
            Assert.That(result.Swapped, Is.EqualTo(new[] { (wanted, satchel) }));

            // Not something else's slot, not a weapon, not what nobody here sells, and nothing for what is stocked.
            Assert.Multiple(() =>
            {
                Assert.That(Choose(wanted, "AU14UPPNavalInfantryHelmet"), Is.False);
                Assert.That(Choose(wanted, "RMCWeaponRifleM54C"), Is.False);
                Assert.That(Choose("RMCWeaponRifleL42A", closest), Is.False);
                Assert.That(Choose(wanted, "CMSatchelMarine"), Is.False);
                Assert.That(Choose(satchel, closest), Is.False);
            });

            Assert.That(Choose(wanted, null), Is.True);
            Assert.That((Swap().Issued, Swap().Chosen), Is.EqualTo((closest, false)));
            Assert.That(saved.Replacements![wanted], Is.EqualTo(new[] { "CMSatchelMarine" }));
        });
    }

    [Test]
    public async Task ChosenWeaponsBringTheirMagazines()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            const string rifle = "RMCWeaponRifleL42A";
            const string other = "RMCWeaponRifleM54C";
            var builder = Server.System<CMULoadoutBuilderSystem>();
            var (human, vendor, comp) = Setup(map.GridCoords, "CMULoadoutMatchTestArmory");
            var loadout = new CMUSavedLoadout
            {
                Name = "Test",
                Slots =
                {
                    ["suitstorage"] = new CMULoadoutItem
                    {
                        Proto = rifle,
                        Contents = new List<CMULoadoutItem>
                        {
                            new() { Proto = "RMCMagazineRifleL42A", Container = "gun_magazine" },
                            new() { Proto = "RMCAttachmentSuppressor", Container = "rmc-aslot-barrel" },
                            new() { Proto = "RMCAttachmentBipod", Container = "rmc-aslot-underbarrel" },
                            new() { Proto = "CMCrowbar", Container = "rmc-aslot-rail" },
                        },
                    },
                    ["back"] = new CMULoadoutItem
                    {
                        Proto = "CMBackpackMarine",
                        Contents = new List<CMULoadoutItem>
                        {
                            new() { Proto = "RMCMagazineRifleL42A", Container = "storagebase" },
                            new() { Proto = "RMCMagazineRifleL42AAP", Container = "storagebase" },
                        },
                    },
                },
            };
            var saved = new CMUSavedLoadoutList { Loadouts = { loadout } };
            CMULoadoutStock Stock() => builder.Estimate(human, vendor, loadout, comp, saved.Replacements)!;

            // Nothing is swapped unasked, and only a gun of the same sort is offered.
            var before = Stock();
            Assert.That(before.Swaps[rifle].Issued, Is.Null);
            Assert.That(before.Swaps[rifle].Options, Is.EqualTo(new[] { other }));
            Assert.That(before.Swaps, Has.Count.EqualTo(1));
            Assert.That(before.Missing, Has.Count.EqualTo(7));

            Assert.That(builder.TrySetReplacement(human, vendor, comp, saved, rifle, "RMCWeaponPistolM77"), Is.False);
            Assert.That(builder.TrySetReplacement(human, vendor, comp, saved, rifle, "RMCWeaponShotgunM3717"), Is.False);
            Assert.That(builder.TrySetReplacement(human, vendor, comp, saved, rifle, other), Is.True);

            var after = Stock();
            Assert.That((after.Swaps[rifle].Issued, after.Swaps[rifle].Chosen), Is.EqualTo((other, true)));
            Assert.That(after.Swaps["RMCMagazineRifleL42A"].Issued, Is.EqualTo("CMMagazineRifleM54C"));
            Assert.That(after.Swaps["RMCMagazineRifleL42AAP"].Issued, Is.EqualTo("CMMagazineRifleM54CAP"));
            var items = loadout.Flatten().ToList();
            Assert.That(after.Missing.ToDictionary(m => items[m.Key].Proto, m => m.Value), Is.EquivalentTo(new Dictionary<string, CMULoadoutShortage>
            {
                ["RMCAttachmentBipod"] = CMULoadoutShortage.NotStocked,
                ["CMCrowbar"] = CMULoadoutShortage.Unfit,
            }));

            // What is inside something that doesn't fit is left out with it.
            var holding = new CMULoadoutItem { Proto = "CMCrowbar", Container = "rmc-aslot-rail", Contents = new List<CMULoadoutItem> { new() { Proto = "CMBootsBlack" } } };
            var odd = new CMUSavedLoadout { Slots = { ["suitstorage"] = new CMULoadoutItem { Proto = rifle, Contents = new List<CMULoadoutItem> { holding } } } };
            Assert.That(builder.Estimate(human, vendor, odd, comp, saved.Replacements)!.Missing.Values, Is.EqualTo(new[] { CMULoadoutShortage.Unfit, CMULoadoutShortage.Unfit }));

            var result = builder.Print(human, vendor, loadout, comp, saved.Replacements);
            Assert.That(result.Unavailable, Is.EquivalentTo(new[] { "RMCAttachmentBipod", "CMCrowbar" }));
            Assert.That(result.Swapped, Does.Contain((rifle, other)));
            var packed = SEntMan.GetComponent<StorageComponent>(result.Kit!.Value).Container.ContainedEntities;
            Assert.That(packed.Select(Prototype), Is.EquivalentTo(new[] { other, "CMBackpackMarine" }));
            Assert.That(Inside(packed.Single(i => Prototype(i) == other)), Is.EquivalentTo(new[]
            {
                "CMMagazineRifleM54C", "RMCAttachmentSuppressor", "RMCAttachmentM54CStockCollapsible", "RMCAttachmentU1GrenadeLauncher",
            }));
            Assert.That(Inside(packed.Single(i => Prototype(i) == "CMBackpackMarine")), Is.EquivalentTo(new[] { "CMMagazineRifleM54C", "CMMagazineRifleM54CAP" }));

            // Saved as it was, and with the only one gone the viewer says so.
            Assert.That(loadout.Slots["suitstorage"].Proto, Is.EqualTo(rifle));
            Assert.That(Stock().Missing[items.FindIndex(i => i.Proto == rifle)], Is.EqualTo(CMULoadoutShortage.OutOfStock).Or.EqualTo(CMULoadoutShortage.Limit));
        });
    }

    [Test]
    public async Task PlayersChooseAttachmentsAndAmmo()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            const string stocked = "RMCWeaponRifleM54C";
            const string mag = "CMMagazineRifleM54C";
            const string armorPiercing = "CMMagazineRifleM54CAP";
            const string extended = "CMMagazineRifleM54CExt";
            const string incendiary = "RMCMagazineRifleM54CIncendiary";
            const string charger = "RMCAttachmentBarrelCharger";
            const string suppressor = "RMCAttachmentSuppressor";
            var builder = Server.System<CMULoadoutBuilderSystem>();
            var (human, vendor, comp) = Setup(map.GridCoords, "CMULoadoutMatchTestParts");
            var saved = new CMUSavedLoadoutList();
            CMULoadoutStock Stock(CMUSavedLoadout loadout) => builder.Estimate(human, vendor, loadout, comp, saved.Replacements)!;
            bool Choose(string wanted, string? issued) => builder.TrySetReplacement(human, vendor, comp, saved, wanted, issued);

            // On a gun that is stocked, nothing is swapped unasked.
            var own = Kit(stocked, new[] { (mag, "gun_magazine"), (charger, "rmc-aslot-barrel") }, incendiary, charger);
            var before = Stock(own);
            Assert.That(before.Swaps.Keys, Is.EquivalentTo(new[] { charger, incendiary }));
            Assert.That(before.Swaps.Values.Select(s => s.Issued), Is.All.Null);
            Assert.That(before.Swaps[charger].Options, Is.EqualTo(new[] { suppressor }));
            Assert.That(before.Swaps[incendiary].Options, Is.EquivalentTo(new[] { mag, armorPiercing, extended }));
            Assert.That(before.Missing, Has.Count.EqualTo(3));

            Assert.That(Choose(charger, mag), Is.False);
            Assert.That(Choose(incendiary, suppressor), Is.False);
            Assert.That(Choose(incendiary, "CMBackpackMarine"), Is.False);
            Assert.That(Choose(charger, suppressor), Is.True);
            Assert.That(Choose(incendiary, armorPiercing), Is.True);

            // The spare in the bag stays what it is: only the one on the gun has a mount to fit.
            Assert.That(Stock(own).Missing.Values, Is.EqualTo(new[] { CMULoadoutShortage.NotStocked }));
            var result = builder.Print(human, vendor, own, comp, saved.Replacements);
            Assert.That(result.Unavailable, Is.EqualTo(new[] { charger }));
            Assert.That(result.Swapped, Is.EquivalentTo(new[] { (charger, suppressor), (incendiary, armorPiercing) }));
            // Saved without the stock and launcher it comes with, so those are taken off.
            Assert.That(Packed(result, stocked), Is.EquivalentTo(new[] { mag, suppressor }));
            Assert.That(Packed(result, "CMBackpackMarine"), Is.EquivalentTo(new[] { armorPiercing }));

            // On a gun chosen in place of the saved one, ammo is matched until they choose, and slings are kept.
            const string rifle = "RMCWeaponRifleL42A";
            const string old = "RMCMagazineRifleL42A";
            const string sling = "AU14AttachmentTwoPointSling";
            const string laser = "RMCAttachmentLaserSight";
            var foreign = Kit(rifle, new[]
            {
                (old, "gun_magazine"), ("RMCAttachmentBipod", "rmc-aslot-underbarrel"), (sling, "cmu-aslot-sling"),
            }, old);
            Assert.That(Choose(rifle, stocked), Is.True);
            var swaps = Stock(foreign).Swaps;
            Assert.That((swaps[old].Issued, swaps[old].Chosen), Is.EqualTo((mag, false)));
            Assert.That(swaps[old].Options, Is.EquivalentTo(new[] { mag, armorPiercing, extended }));
            Assert.That(swaps["RMCAttachmentBipod"].Issued, Is.Null);
            Assert.That(swaps["RMCAttachmentBipod"].Options, Is.EqualTo(new[] { laser }));

            Assert.That(Choose(old, extended), Is.True);
            Assert.That(Choose("RMCAttachmentBipod", laser), Is.True);
            var after = Stock(foreign);
            Assert.That((after.Swaps[old].Issued, after.Swaps[old].Chosen), Is.EqualTo((extended, true)));
            Assert.That(after.Missing, Is.Empty);

            // One that doesn't fit the gun is taken for no choice.
            saved.Replacements![old].Insert(0, "CMMagazineSMGM63");
            result = builder.Print(human, vendor, foreign, comp, saved.Replacements);
            Assert.That(result.Unavailable, Is.Empty);
            Assert.That(Packed(result, stocked), Is.EquivalentTo(new[] { extended, laser, sling, "RMCAttachmentM54CStockCollapsible" }));
            Assert.That(Packed(result, "CMBackpackMarine"), Is.EquivalentTo(new[] { extended }));

            Assert.That(Choose(old, null), Is.True);
            Assert.That(Stock(foreign).Swaps[old].Issued, Is.EqualTo(mag));
        });

        CMUSavedLoadout Kit(string gun, (string Proto, string Container)[] parts, params string[] bag)
        {
            return new CMUSavedLoadout
            {
                Name = "Test",
                Slots =
                {
                    ["suitstorage"] = new CMULoadoutItem
                    {
                        Proto = gun,
                        Contents = parts.Select(p => new CMULoadoutItem { Proto = p.Proto, Container = p.Container }).ToList(),
                    },
                    ["back"] = new CMULoadoutItem
                    {
                        Proto = "CMBackpackMarine",
                        Contents = bag.Select(p => new CMULoadoutItem { Proto = p, Container = "storagebase" }).ToList(),
                    },
                },
            };
        }

        IEnumerable<string?> Packed(CMULoadoutBuildResult result, string item)
        {
            return Inside(SEntMan.GetComponent<StorageComponent>(result.Kit!.Value).Container.ContainedEntities.Single(i => Prototype(i) == item));
        }
    }

    private static CMULoadoutItem Item(string proto, params string[] contents)
    {
        return new CMULoadoutItem
        {
            Proto = proto,
            Contents = contents.Length == 0
                ? null
                : contents.Select(c => new CMULoadoutItem { Proto = c, Container = "storagebase" }).ToList(),
        };
    }

    [Test]
    public async Task EstimateSaysWhatIsMissingAndWhatItCosts()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var builder = Server.System<CMULoadoutBuilderSystem>();
            var (human, vendor, comp) = Setup(map.GridCoords, "CMULoadoutTopUpTestStock");
            var user = SEntMan.EnsureComponent<CMVendorUserComponent>(human);
            Server.System<SharedCMAutomatedVendorSystem>().SetPoints((human, user), 25);
            var loadout = new CMUSavedLoadout
            {
                Slots =
                {
                    ["shoes"] = Item("CMBootsBlack"),
                    ["gloves"] = Item("CMHandsBlackMarine"),
                    ["head"] = Item("ArmorHelmetM10"),
                    ["mask"] = Item("ArmorHelmetM10"),
                    ["belt"] = Item("CMULoadoutTopUpTestGone", "CMCrowbar"),
                    ["back"] = Item("CMBackpackMarine", "CMCrowbar", "CMCrowbar", "CMCrowbar"),
                    ["suitstorage"] = Item("RMCWeaponRifleL42A"),
                    ["pocket1"] = Item("CMM11Knife"),
                },
            };

            var stock = builder.Estimate(human, vendor, loadout, comp)!;
            var items = loadout.Flatten().ToList();
            var missing = stock.Missing.OrderBy(m => m.Key).Select(m => (items[m.Key].Proto, m.Value));
            Assert.Multiple(() =>
            {
                Assert.That(missing, Is.EqualTo(new[]
                {
                    ("CMHandsBlackMarine", CMULoadoutShortage.OutOfStock),
                    ("ArmorHelmetM10", CMULoadoutShortage.Limit),
                    ("CMULoadoutTopUpTestGone", CMULoadoutShortage.Gone),
                    ("CMCrowbar", CMULoadoutShortage.Container),
                    ("CMCrowbar", CMULoadoutShortage.Points),
                    ("RMCWeaponRifleL42A", CMULoadoutShortage.NotStocked),
                    ("CMM11Knife", CMULoadoutShortage.Restricted),
                }));
                Assert.That((stock.Available, stock.Total), Is.EqualTo((5, 12)));
                Assert.That(stock.Costs, Is.EqualTo(new[] { new CMULoadoutCost(null, 20, 25) }));
                Assert.That(user.Points, Is.EqualTo(25), "estimating spent points");
            });
        });
    }

    [Test]
    public async Task TopUpPrintsOnlyWhatIsNotCarried()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var builder = Server.System<CMULoadoutBuilderSystem>();
            var inventory = Server.System<InventorySystem>();
            var storage = Server.System<SharedStorageSystem>();
            var (human, vendor, comp) = Setup(map.GridCoords, "CMULoadoutTopUpTestStock");
            Server.System<SharedCMAutomatedVendorSystem>().SetPoints((human, SEntMan.EnsureComponent<CMVendorUserComponent>(human)), 45);
            var loadout = new CMUSavedLoadout
            {
                Name = "Test",
                Slots =
                {
                    ["shoes"] = Item("CMBootsBlack"),
                    ["back"] = Item("CMBackpackMarine", "CMCrowbar", "CMCrowbar"),
                    ["suitstorage"] = Item("RMCWeaponRifleM54C"),
                },
            };

            // The backpack with one crowbar of two, and the rifle in hand rather than slung. No boots.
            var backpack = SEntMan.SpawnAtPosition("CMBackpackMarine", map.GridCoords);
            Assert.That(inventory.TryEquip(human, backpack, "back", silent: true, force: true), Is.True);
            Assert.That(storage.Insert(backpack, SEntMan.SpawnAtPosition("CMCrowbar", map.GridCoords), out _, playSound: false), Is.True);
            Assert.That(Server.System<SharedHandsSystem>().TryPickupAnyHand(human, SEntMan.SpawnAtPosition("RMCWeaponRifleM54C", map.GridCoords)), Is.True);

            var result = builder.Print(human, vendor, loadout, comp, topUp: true);
            Assert.That(result.Complete, Is.False);
            var packed = SEntMan.GetComponent<StorageComponent>(result.Kit!.Value).Container.ContainedEntities;
            Assert.That(packed.Select(i => Prototype(i)),
                Is.EquivalentTo(new[] { "CMBootsBlack", "CMCrowbar" }));

            // With those put on, there is nothing left to print.
            foreach (var item in packed.ToList())
            {
                if (Prototype(item) == "CMCrowbar")
                    Assert.That(storage.Insert(backpack, item, out _, playSound: false), Is.True);
                else
                    Assert.That(inventory.TryEquip(human, item, "shoes", silent: true, force: true), Is.True);
            }

            var again = builder.Print(human, vendor, loadout, comp, topUp: true);
            Assert.That(again.Complete, Is.True);
            Assert.That(again.Kit, Is.Null);
        });
    }

    [TestCase("CMULoadoutAccessoryTestUniforms", "AU14FatiguesDesertRMC")]
    [TestCase("CMULoadoutAccessoryTestPatches", "JumpsuitMarine")]
    public async Task ChevronAndPatchesBecomeTheWearersOwn(string stock, string uniform)
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var builder = Server.System<CMULoadoutBuilderSystem>();
            var containers = Server.System<SharedContainerSystem>();
            var (human, vendor, comp) = Setup(map.GridCoords, stock);

            var worn = SEntMan.SpawnAtPosition("AU14FatiguesDesertRMC", map.GridCoords);
            Assert.That(containers.Insert(SEntMan.SpawnAtPosition("AU14ChevronRMCCorporal", map.GridCoords), containers.GetContainer(worn, Accessories)), Is.True);
            Assert.That(Server.System<InventorySystem>().TryEquip(human, worn, "jumpsuit", silent: true, force: true), Is.True);

            var loadout = new CMUSavedLoadout
            {
                Name = "Test",
                Slots =
                {
                    ["jumpsuit"] = new CMULoadoutItem
                    {
                        Proto = "JumpsuitMarine",
                        Contents = new[] { "AU14ChevronUSCMPrivateFirstClass", "AU14PatchUAFlag", "AU14PatchUSCM" }
                            .Select(p => new CMULoadoutItem { Proto = p, Container = Accessories }).ToList(),
                    },
                },
            };

            var estimate = builder.Estimate(human, vendor, loadout, comp)!;
            Assert.That(estimate.Missing, Is.Empty);
            Assert.That(estimate.Swaps["AU14ChevronUSCMPrivateFirstClass"].Issued, Is.EqualTo("AU14ChevronRMCCorporal"));

            var result = builder.Print(human, vendor, loadout, comp);
            Assert.That(result.Unavailable, Is.Empty);
            var printed = SEntMan.GetComponent<StorageComponent>(result.Kit!.Value).Container.ContainedEntities.Single();
            Assert.That(Prototype(printed), Is.EqualTo(uniform));
            var accessories = containers.GetContainer(printed, Accessories).ContainedEntities;
            Assert.That(accessories.Select(Prototype), Is.EquivalentTo(new[] { "AU14ChevronRMCCorporal", "AU14RMCPatch", "AU14TWEPatch" }));

            // Only its owner can wear the chevron.
            var chevron = accessories.Single(SEntMan.HasComponent<RankChangerComponent>);
            Assert.That(SEntMan.GetComponent<UniformAccessoryComponent>(chevron).User, Is.EqualTo(SEntMan.GetNetEntity(human)));

            // Someone in their platoon's uniform already has all of it.
            if (uniform == "AU14FatiguesDesertRMC")
                Assert.That(builder.Print(human, vendor, loadout, comp, topUp: true).Complete, Is.True);
        });
    }

    [Test]
    public async Task OwnUniformsPatchesCountAsSupplied()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var builder = Server.System<CMULoadoutBuilderSystem>();
            // Sells the uniform but not its patches.
            var (human, vendor, comp) = Setup(map.GridCoords, "CMULoadoutAccessoryTestUniforms");
            var worn = SEntMan.SpawnAtPosition("AU14FatiguesDesertRMC", map.GridCoords);
            Assert.That(Server.System<InventorySystem>().TryEquip(human, worn, "jumpsuit", silent: true, force: true), Is.True);

            var loadout = new CMUSavedLoadout { Name = "Test", Slots = builder.Capture(human) };
            Assert.That(loadout.CountItems(), Is.EqualTo(3));
            Assert.That(builder.Estimate(human, vendor, loadout, comp)!.Missing, Is.Empty);
            Assert.That(builder.Print(human, vendor, loadout, comp).Unavailable, Is.Empty);
        });
    }

    /// <summary>Rounds in slots are gear, rounds in a gun are its own.</summary>
    [Test]
    public async Task RoundsStayWithWhatHoldsThem()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var builder = Server.System<CMULoadoutBuilderSystem>();
            var (human, vendor, comp) = Setup(map.GridCoords, "CMULoadoutAccessoryTestUniforms");
            comp.Economy = CMULoadoutEconomy.Free;
            var inventory = Server.System<InventorySystem>();
            inventory.TryEquip(human, SEntMan.SpawnAtPosition("AU14FatiguesDesertRMC", map.GridCoords), "jumpsuit", silent: true, force: true);
            Assert.That(inventory.TryEquip(human, SEntMan.SpawnAtPosition("RMCPouchFlareFilled", map.GridCoords), "pocket1", silent: true, force: true), Is.True);

            Assert.That(inventory.TryGetSlotEntity(human, "pocket1", out var worn), Is.True);
            var flares = Held(worn!.Value).Count;
            Assert.That(flares, Is.GreaterThan(0));
            var slots = builder.Capture(human);
            slots.Remove("jumpsuit");

            // As saved before loaded rounds were left out.
            slots["back"] = new CMULoadoutItem
            {
                Proto = "RMCWeaponRifleL24",
                Contents = new List<CMULoadoutItem> { new() { Proto = "RMCCartridgeRifleL24AP", Container = "gone" } },
            };

            var result = builder.Print(human, vendor, new CMUSavedLoadout { Name = "Test", Slots = slots }, comp);
            var packed = SEntMan.GetComponent<StorageComponent>(result.Kit!.Value).Container.ContainedEntities;
            Assert.That(packed.Select(Prototype), Is.EquivalentTo(new[] { "RMCPouchFlareFilled", "RMCWeaponRifleL24" }));
            var pouch = packed.Single(p => Prototype(p) == "RMCPouchFlareFilled");
            Assert.That(Held(pouch), Has.Count.EqualTo(flares));
        });
    }

    /// <summary>
    ///     A bottle or packet with its normal pills is saved as one item and printed full. One that was changed lists its pills.
    /// </summary>
    [TestCase("CMPillCanisterKelotane")]
    [TestCase("CMPacketPillsTricordrazine")]
    [TestCase("AU14PacketPillsTramadol")]
    public async Task FullPillBottlesAreOneItem(string bottle)
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var builder = Server.System<CMULoadoutBuilderSystem>();
            var inventory = Server.System<InventorySystem>();
            var storage = Server.System<SharedStorageSystem>();
            var (human, vendor, comp) = Setup(map.GridCoords, "CMULoadoutBottleTestStock");
            var bag = SEntMan.SpawnAtPosition("CMBackpackMarine", map.GridCoords);
            Assert.That(inventory.TryEquip(human, bag, "back", silent: true, force: true), Is.True);
            var full = SEntMan.SpawnAtPosition(bottle, map.GridCoords);
            var pills = SEntMan.GetComponent<StorageComponent>(full).Container.ContainedEntities.ToList();
            Assert.That(pills, Is.Not.Empty);
            Assert.That(storage.Insert(bag, full, out _, playSound: false), Is.True);

            var loadout = new CMUSavedLoadout { Name = "Test", Category = "CMULoadoutGeneral", Slots = builder.Capture(human) };
            var saved = loadout.Slots["back"].Contents!.Single();
            Assert.That(saved.Filled, Is.True);
            Assert.That(saved.Contents, Is.Null);
            var stored = CMULoadoutStorageSystem.Serialize(new CMUSavedLoadoutList { Loadouts = { loadout } });
            Assert.That(CMULoadoutStorageSystem.Deserialize(stored).Loadouts[0].Slots["back"].Contents![0].Filled, Is.True);
            Assert.That(builder.Estimate(human, vendor, loadout, comp)!.Missing, Is.Empty);
            AssertPrintsFull(loadout, false);

            // As full bottles were saved before.
            var listed = new CMUSavedLoadout { Name = "Test", Slots = builder.Capture(human) };
            var old = listed.Slots["back"].Contents!.Single();
            old.Filled = null;
            old.Contents = pills.Select(p => new CMULoadoutItem { Proto = Prototype(p)!, Container = "storagebase" }).ToList();
            Assert.That(builder.Estimate(human, vendor, listed, comp)!.Missing, Is.Empty);
            AssertPrintsFull(listed, false);

            Assert.That(builder.Print(human, vendor, loadout, comp, topUp: true).Complete, Is.True);
            Assert.That(builder.Print(human, vendor, listed, comp, topUp: true).Complete, Is.True);

            // One taken: it is still theirs, but no longer what it came as.
            SEntMan.DeleteEntity(pills[0]);
            var opened = builder.Capture(human)["back"].Contents!.Single();
            Assert.That(opened.Filled, Is.Null);
            Assert.That(opened.Contents, Has.Count.EqualTo(pills.Count - 1));
            Assert.That(builder.Print(human, vendor, loadout, comp, topUp: true).Complete, Is.True);

            // Emptied, a top-up brings a full one, unless it was saved empty.
            foreach (var pill in pills.Skip(1))
            {
                SEntMan.DeleteEntity(pill);
            }

            var empty = new CMUSavedLoadout { Name = "Test", Slots = builder.Capture(human) };
            Assert.That(empty.Slots["back"].Contents!.Single().Filled, Is.Null);
            Assert.That(builder.Print(human, vendor, empty, comp, topUp: true).Complete, Is.True);
            AssertPrintsFull(loadout, true);
            return;

            void AssertPrintsFull(CMUSavedLoadout kit, bool topUp)
            {
                var result = builder.Print(human, vendor, kit, comp, topUp: topUp);
                Assert.That(result.Unavailable, Is.Empty);
                var packed = SEntMan.GetComponent<StorageComponent>(result.Kit!.Value).Container.ContainedEntities;
                var from = topUp ? packed : SEntMan.GetComponent<StorageComponent>(packed.Single()).Container.ContainedEntities;
                var printed = from.Single();
                Assert.That(Prototype(printed), Is.EqualTo(bottle));
                Assert.That(SEntMan.GetComponent<StorageComponent>(printed).Container.ContainedEntities, Has.Count.EqualTo(pills.Count));
            }
        });
    }

    /// <summary>A field ration's food is random, so it is one item, and a kit saved with the food listed isn't short of any.</summary>
    [Test]
    public async Task MealsAreOneItem()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            const string meal = "CMMRE";
            var builder = Server.System<CMULoadoutBuilderSystem>();
            var (human, vendor, comp) = Setup(map.GridCoords, "CMULoadoutBottleTestStock");
            var bag = SEntMan.SpawnAtPosition("CMBackpackMarine", map.GridCoords);
            Assert.That(Server.System<InventorySystem>().TryEquip(human, bag, "back", silent: true, force: true), Is.True);
            var ration = SEntMan.SpawnAtPosition(meal, map.GridCoords);
            var food = SEntMan.GetComponent<StorageComponent>(ration).Container.ContainedEntities.ToList();
            Assert.That(Server.System<SharedStorageSystem>().Insert(bag, ration, out _, playSound: false), Is.True);

            var old = new CMUSavedLoadout { Name = "Test", Slots = builder.Capture(human) };
            var saved = old.Slots["back"].Contents!.Single();
            Assert.That(saved.Filled, Is.True);
            Assert.That(saved.Contents, Is.Null);

            // As they were saved before.
            saved.Filled = null;
            saved.Contents = food.Select(f => new CMULoadoutItem { Proto = Prototype(f)!, Container = "storagebase" }).ToList();
            builder.CompactMeals(old);
            Assert.That(saved.Filled, Is.True);
            Assert.That(saved.Contents, Is.Null);

            Assert.That(builder.Estimate(human, vendor, old, comp)!.Missing, Is.Empty);
            Assert.That(builder.Print(human, vendor, old, comp, topUp: true).Complete, Is.True);
            var result = builder.Print(human, vendor, old, comp);
            Assert.That(result.Unavailable, Is.Empty);
            var printed = Held(Held(result.Kit!.Value).Single()).Single();
            Assert.That(Prototype(printed), Is.EqualTo(meal));
            Assert.That(Held(printed), Is.Not.Empty);

            // Eaten, a top-up brings another.
            foreach (var item in food)
            {
                SEntMan.DeleteEntity(item);
            }

            Assert.That(builder.Print(human, vendor, old, comp, topUp: true).Bought, Is.EqualTo(1));

            // Saved eaten, it is still a meal.
            var eaten = new CMUSavedLoadout { Name = "Test", Slots = builder.Capture(human) };
            builder.CompactMeals(eaten);
            Assert.That(eaten.Slots["back"].Contents!.Single().Filled, Is.True);
        });
    }

    /// <summary>Some platoons only sell their rifles in a gun case. One case supplies the gun, and all else in it is packed too.</summary>
    [Test]
    public async Task GunsAreTakenFromTheirCases()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            const string rifle = "RMCWeaponRifleAK4047";
            var builder = Server.System<CMULoadoutBuilderSystem>();
            var (human, vendor, comp) = Setup(map.GridCoords, "CMULoadoutCaseTestStock");
            var loadout = new CMUSavedLoadout { Name = "Test", Slots = { ["suitstorage"] = new CMULoadoutItem { Proto = rifle } } };

            var unopened = SEntMan.SpawnAtPosition("RuMCGunAK4047Case", map.GridCoords);
            var cased = SEntMan.GetComponent<StorageComponent>(unopened).Container.ContainedEntities.Select(Prototype).ToList();

            Assert.That(builder.Estimate(human, vendor, loadout, comp)!.Missing, Is.Empty);
            var result = builder.Print(human, vendor, loadout, comp);
            Assert.That(result.Unavailable, Is.Empty);
            Assert.That(SEntMan.GetComponent<StorageComponent>(result.Kit!.Value).Container.ContainedEntities.Select(Prototype), Is.EquivalentTo(cased));

            // The case was their one primary weapon.
            Assert.That(builder.Print(human, vendor, loadout, comp).Unavailable, Is.EqualTo(new[] { rifle }));
        });
    }

    /// <summary>What comes in webbing packed loose stays in it, so the estimate doesn't promise it to the bag as well.</summary>
    [Test]
    public async Task LooseWebbingKeepsItsTools()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var builder = Server.System<CMULoadoutBuilderSystem>();
            var (human, vendor, comp) = Setup(map.GridCoords, "CMULoadoutBottleTestStock");
            CMULoadoutItem Scalpel() => new() { Proto = "CMScalpel", Container = "storagebase" };
            var loadout = new CMUSavedLoadout
            {
                Name = "Test",
                Slots =
                {
                    ["back"] = new CMULoadoutItem
                    {
                        Proto = "CMBackpackMarine",
                        Contents = new List<CMULoadoutItem>
                        {
                            new() { Proto = "CMWebbingSurgicalGreen", Container = "storagebase", Contents = new List<CMULoadoutItem> { Scalpel() } },
                            Scalpel(),
                        },
                    },
                },
            };

            var items = loadout.Flatten().ToList();
            var missing = builder.Estimate(human, vendor, loadout, comp)!.Missing.Select(m => items[m.Key].Proto).ToList();
            Assert.That(missing, Is.EqualTo(new[] { "CMScalpel" }));
            Assert.That(builder.Print(human, vendor, loadout, comp).Unavailable, Is.EqualTo(missing));
        });
    }

    /// <summary>The same for a flare pouch, whose flares are each in a slot, and which doesn't stand for flares saved loose.</summary>
    [Test]
    public async Task FullFlarePouchesAreOneItem()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            const string pouch = "RMCPouchFlareFilled";
            var builder = Server.System<CMULoadoutBuilderSystem>();
            var (human, vendor, comp) = Setup(map.GridCoords, "CMULoadoutBottleTestStock");
            var worn = SEntMan.SpawnAtPosition(pouch, map.GridCoords);
            Assert.That(Server.System<InventorySystem>().TryEquip(human, worn, "pocket1", silent: true, force: true), Is.True);
            var flares = Held(worn);
            Assert.That(flares, Is.Not.Empty);

            var loadout = new CMUSavedLoadout { Name = "Test", Slots = builder.Capture(human) };
            Assert.That(loadout.Slots["pocket1"].Filled, Is.True);
            Assert.That(loadout.CountItems(), Is.EqualTo(1));
            Assert.That(builder.Estimate(human, vendor, loadout, comp)!.Missing, Is.Empty);
            Assert.That(Held(Printed(loadout, false)), Has.Count.EqualTo(flares.Count));
            Assert.That(builder.Print(human, vendor, loadout, comp, topUp: true).Complete, Is.True);

            // As saved before, with every flare listed. They come with the pouch, so none is missing.
            var listed = new CMUSavedLoadout { Name = "Test", Slots = { ["pocket1"] = new CMULoadoutItem { Proto = pouch } } };
            listed.Slots["pocket1"].Contents = SEntMan.GetComponent<ContainerManagerComponent>(worn).Containers
                .Where(c => c.Value.ContainedEntities.Count > 0)
                .Select(c => new CMULoadoutItem { Proto = "CMFlare", Container = c.Key })
                .ToList();
            Assert.That(listed.CountItems(), Is.EqualTo(flares.Count + 1));
            Assert.That(builder.Estimate(human, vendor, listed, comp)!.Missing, Is.Empty);
            Assert.That(Held(Printed(listed, false)), Has.Count.EqualTo(flares.Count));
            Assert.That(builder.Print(human, vendor, listed, comp, topUp: true).Complete, Is.True);

            // The pouch's flares aren't the one saved in a helmet.
            var loose = new CMUSavedLoadout { Name = "Test", Slots = builder.Capture(human) };
            loose.Slots["head"] = new CMULoadoutItem { Proto = "CMFlare" };
            Assert.That(builder.Print(human, vendor, loose, comp, topUp: true).Unavailable, Is.EqualTo(new[] { "CMFlare" }));

            SEntMan.DeleteEntity(flares[0]);
            Assert.That(builder.Capture(human)["pocket1"].Contents, Has.Count.EqualTo(flares.Count - 1));
            Assert.That(builder.Print(human, vendor, loadout, comp, topUp: true).Complete, Is.True);

            foreach (var flare in flares.Skip(1))
            {
                SEntMan.DeleteEntity(flare);
            }

            Assert.That(Held(Printed(loadout, true)), Has.Count.EqualTo(flares.Count));
            return;

            EntityUid Printed(CMUSavedLoadout kit, bool topUp)
            {
                var result = builder.Print(human, vendor, kit, comp, topUp: topUp);
                Assert.That(result.Unavailable, Is.Empty);
                return SEntMan.GetComponent<StorageComponent>(result.Kit!.Value).Container.ContainedEntities.Single();
            }
        });
    }

    /// <summary>Every kind of flare pack and pouch that comes filled. An emptied pack is replaced when topping up.</summary>
    [TestCase("CMPackFlare")]
    [TestCase("RMCPackFlareCAS")]
    [TestCase("RMCPackFlareL96")]
    [TestCase("AU14PackFlareRMC")]
    [TestCase("RuMCPackFlareWhite")]
    [TestCase("RuMCPackFlareRed")]
    [TestCase("RuMCPackFlareGreen")]
    [TestCase("RMCPouchFlareL96Filled")]
    [TestCase("AU14PouchFlareFilledRMC")]
    [TestCase("RuMCUPPPouchFlareFill")]
    public async Task FullFlareHoldersAreOneItem(string proto)
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var builder = Server.System<CMULoadoutBuilderSystem>();
            var (human, vendor, comp) = Setup(map.GridCoords, "CMULoadoutBottleTestStock");
            var bag = SEntMan.SpawnAtPosition("CMBackpackMarine", map.GridCoords);
            Assert.That(Server.System<InventorySystem>().TryEquip(human, bag, "back", silent: true, force: true), Is.True);
            var holder = SEntMan.SpawnAtPosition(proto, map.GridCoords);
            var flares = Held(holder);
            Assert.That(flares, Is.Not.Empty);
            Assert.That(Server.System<SharedContainerSystem>().Insert(holder, SEntMan.GetComponent<StorageComponent>(bag).Container, force: true), Is.True);

            var loadout = new CMUSavedLoadout { Name = "Test", Slots = builder.Capture(human) };
            var saved = loadout.Slots["back"].Contents!.Single();
            Assert.That(saved.Filled, Is.True);
            Assert.That(saved.Contents, Is.Null);
            Assert.That(builder.Print(human, vendor, loadout, comp, topUp: true).Complete, Is.True);

            foreach (var flare in flares)
            {
                SEntMan.DeleteEntity(flare);
            }

            comp.Economy = CMULoadoutEconomy.Free;
            var printed = SEntMan.GetComponent<StorageComponent>(builder.Print(human, vendor, loadout, comp, topUp: true).Kit!.Value).Container.ContainedEntities.Single();
            Assert.That(Prototype(printed), Is.EqualTo(proto));
            Assert.That(Held(printed), Has.Count.EqualTo(flares.Count));
        });
    }

    /// <summary>What is directly in any of an item's containers.</summary>
    private List<EntityUid> Held(EntityUid uid)
    {
        return SEntMan.GetComponent<ContainerManagerComponent>(uid).Containers.Values.SelectMany(c => c.ContainedEntities).ToList();
    }

    /// <summary>The items in an item, less loaded rounds.</summary>
    private IEnumerable<string?> Inside(EntityUid uid)
    {
        return SEntMan.GetComponent<ContainerManagerComponent>(uid).Containers.Values
            .SelectMany(c => c.ContainedEntities)
            .Where(e => SEntMan.HasComponent<ItemComponent>(e) && !SEntMan.HasComponent<CartridgeAmmoComponent>(e))
            .Select(Prototype);
    }

    private string? Prototype(EntityUid uid)
    {
        return SEntMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID;
    }
}
