using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.CMU14.Round;
using Content.Server.CMU14.Vendors.Loadouts;
using Content.Server.Mind;
using Content.Server.Roles;
using Content.Server.Station.Systems;
using Content.Shared.CMU14.MedVendorLock;
using Content.Shared.CMU14.util;
using Content.Shared.CMU14.Vendors.Loadouts;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.CMU14.Vendors;

/// <summary>The kits in default_kits.yml, printed from the real vendors of the platoon each is for.</summary>
public sealed class CMULoadoutDefaultsTest : GameTest
{
    /// <summary>The ship's own medical vendors, which corpsmen use beside their platoon's.</summary>
    private const string MedicalVendor = "AU14GeneralMedicalVendor";
    private const string BloodVendor = "AU14VendorBlood";

    [Test]
    public async Task PlatoonVendorsSupplyEveryDefaultKit()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var builder = Server.System<CMULoadoutBuilderSystem>();
            var platoons = Server.System<PlatoonSpawnRuleSystem>();
            var before = platoons.SelectedGovforPlatoon;
            Assert.Multiple(() =>
            {
                foreach (var kit in SProtoMan.EnumeratePrototypes<CMUDefaultLoadoutPrototype>())
                {
                    var platoon = SProtoMan.Index<PlatoonPrototype>(kit.Platoon);
                    platoons.SelectedGovforPlatoon = platoon;
                    var human = SpawnMarine(kit, map.GridCoords);
                    var vendor = SEntMan.SpawnAtPosition("CMULoadoutVendorGOVFOR", map.GridCoords);
                    var stock = SProtoMan.Index(platoon.VendorSet!.Value).Vendors.Values
                        .Select(v => v.Id)
                        .Append(MedicalVendor)
                        .Append(BloodVendor)
                        .Distinct()
                        .Select(id => SEntMan.SpawnAtPosition(id, map.GridCoords))
                        .ToList();

                    var loadout = new CMUSavedLoadout { Name = kit.ID, Category = kit.Category, Slots = kit.Slots };
                    var comp = SEntMan.GetComponent<CMULoadoutVendorComponent>(vendor);
                    var items = loadout.Flatten().ToList();

                    // The viewer has to agree with what is printed.
                    var missing = builder.Estimate(human, vendor, loadout, comp)!.Missing;
                    Assert.That(missing.Select(m => $"{items[m.Key].Proto}: {m.Value}"), Is.Empty, $"{kit.ID} as estimated");
                    var result = builder.Print(human, vendor, loadout, comp);
                    Assert.That(result.Unavailable.Concat(result.Invalid), Is.Empty, $"{kit.ID} as printed");
                    Assert.That(result.Swapped, Is.Empty, $"{kit.ID} as printed");

                    foreach (var uid in stock.Append(human).Append(vendor))
                    {
                        SEntMan.DeleteEntity(uid);
                    }
                }
            });

            platoons.SelectedGovforPlatoon = before;
        });
    }

    /// <summary>Medical vendors stay shut in a distress signal until the first landing, to kits too.</summary>
    [Test]
    public async Task LockedMedicalVendorsAreNotBoughtFrom()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var builder = Server.System<CMULoadoutBuilderSystem>();
            var human = SpawnMarine(SProtoMan.Index<CMUDefaultLoadoutPrototype>("CMUDefaultLoadoutUSCMCorpsman"), map.GridCoords);
            var vendor = SEntMan.SpawnAtPosition("CMULoadoutVendorGOVFOR", map.GridCoords);
            var comp = SEntMan.GetComponent<CMULoadoutVendorComponent>(vendor);
            var medical = SEntMan.GetComponent<AU14MedVendorDistressLockComponent>(SEntMan.SpawnAtPosition(MedicalVendor, map.GridCoords));

            medical.Locked = true;
            Assert.That(builder.CountLinkedVendors(human, vendor, comp), Is.Zero);
            medical.Locked = false;
            Assert.That(builder.CountLinkedVendors(human, vendor, comp), Is.EqualTo(1));
        });
    }

    /// <summary>Someone with the job a kit is for, as they join the round.</summary>
    private EntityUid SpawnMarine(CMUDefaultLoadoutPrototype kit, EntityCoordinates coordinates)
    {
        var job = SProtoMan.Index(kit.Category).Jobs[0];
        var human = Server.System<StationSpawningSystem>().SpawnPlayerMob(coordinates, job, null, null);
        var minds = Server.System<MindSystem>();
        var mind = minds.CreateMind(null);
        minds.TransferTo(mind, human);
        Server.System<RoleSystem>().MindAddJobRole(mind, silent: true, jobPrototype: job);
        return human;
    }
}
