using System.Linq;
using System.Numerics;
using Content.Client.CMU14.Vendors.Loadouts;
using Content.Shared.CMU14.Vendors.Loadouts;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Client.CMU14.Interface;

// The loadout vendor screens only open at a vendor, so these open them with made-up kits to look at.
// Nothing is wired: pressing anything raises an event nobody listens to.
public sealed partial class CmuPanelPreviewSystem
{
    private bool OpenLoadoutPreview(string name, ref int opened)
    {
        BaseWindow? window = name switch
        {
            "loadout" => CreateLoadoutPreview(),
            "loadoutsearch" => CreateLoadoutPreview("a"),
            "loadoutviewer" => CreateLoadoutViewerPreview(),
            "loadoutswapped" => CreateLoadoutViewerPreview(swapped: true),
            "loadoutparts" => CreateLoadoutViewerPreview(swapped: true, parts: true),
            "loadoutsave" => new CMULoadoutNameWindow(CMULoadoutNameMode.Save),
            "loadoutimport" => new CMULoadoutNameWindow(CMULoadoutNameMode.Import),
            "loadoutimportlist" => new CMULoadoutImportWindow("Hudson", new List<(CMULoadoutSummary Loadout, string Role)>
            {
                (new("CMULoadoutSquadRifleman", "Smoke and shotgun", 15, "USCM"), "Rifleman"),
                (new("CMULoadoutSquadRifleman", "Night raid", 17, "UPP"), "Rifleman"),
                (new("CMULoadoutPlatoonCorpsman", "Field medic", 22, "USCM"), "Hospital Corpsman"),
            }),
            "loadoutnote" => new CMULoadoutNameWindow(CMULoadoutNameMode.Note, "Breacher", "Bring extra C4"),
            "loadoutduplicate" => new CMULoadoutNameWindow(CMULoadoutNameMode.Duplicate, "Breacher", "Breacher",
                new List<(string Id, string Name)> { ("a", "Rifleman (Line Infantry)"), ("b", "Automatic Rifleman (Line Infantry)") }),
            "loadoutedit" => CreateLoadoutViewerPreview(editing: true),
            "loadoutimportpreview" => CreateLoadoutViewerPreview(preview: true),
            "loadoutadmin" => CreateLoadoutAdminPreview(),
            "loadoutpicture" => CreateLoadoutPicturePreview(),
            "loadoutpublic" => CreateLoadoutViewerPreview(shared: true),
            _ => null,
        };

        if (window == null)
            return false;

        window.OpenCenteredAt(new Vector2(0.2f + opened * 0.36f, 0.4f));
        window.MoveToFront();
        opened++;
        return true;
    }

    private BaseWindow CreateLoadoutPicturePreview()
    {
        var kit = _proto.Index<CMUDefaultLoadoutPrototype>("CMUDefaultLoadoutHAZOPSCorpsman");
        var window = new CMULoadoutPictureWindow();
        window.Show(new CMUSavedLoadout { Category = kit.Category, Name = Loc.GetString(kit.Name), Faction = kit.Platoon, Slots = kit.Slots },
            IoCManager.Resolve<IUserInterfaceManager>().WindowRoot.Size);
        return window;
    }

    private BaseWindow CreateLoadoutAdminPreview()
    {
        var hudson = new CMULoadoutAdminPlayer(new NetUserId(Guid.NewGuid()), "Hudson");
        var window = new CMULoadoutAdminWindow();
        window.SetState(new CMULoadoutAdminEuiState(
            new List<CMULoadoutAdminEntry>
            {
                new(1, new(default, "Reyes99"), "Cpl. Dana Reyes", new("CMULoadoutSquadRifleman", "Point man", 18, "USCM", true), null, 0),
                new(2, hudson, "PFC. Hudson", new("CMULoadoutSquadRifleman", "Smoke and shotgun", 15, "USCM", true), "Stay behind the point man", 0),
            },
            new List<CMULoadoutAdminPlayer> { new(new NetUserId(Guid.NewGuid()), "Vasquez") },
            hudson,
            new List<CMULoadoutAdminEntry>
            {
                new(0, hudson, string.Empty, new("CMULoadoutSquadRifleman", "Smoke and shotgun", 15, "USCM", true), "Stay behind the point man", 0),
                new(0, hudson, string.Empty, new("CMULoadoutPlatoonCorpsman", "Field medic", 22, "UPP"), null, 2),
                new(0, hudson, string.Empty, new("CMULoadoutNoSuchRole", "Old kit", 1), null, 0),
            },
            null));
        return window;
    }

    private CMULoadoutVendorComponent PreviewVendor()
    {
        var proto = _proto.Index<EntityPrototype>("CMULoadoutVendorGOVFOR");
        return proto.TryGetComponent(out CMULoadoutVendorComponent? vendor, EntityManager.ComponentFactory)
            ? vendor
            : new CMULoadoutVendorComponent { Categories = { "CMULoadoutGeneral" } };
    }

    private BaseWindow CreateLoadoutPreview(string? search = null)
    {
        var window = new CMULoadoutVendorWindow { Title = "GOVFOR automated loadout vendor (preview)" };
        window.SetVendor(PreviewVendor());
        window.SetLoadouts(new CMULoadoutVendorListMsg(true,
            new List<CMULoadoutSummary>
            {
                new("CMULoadoutSquadRifleman", "Breacher", 14, "USCM", isPublic: true, pinned: true),
                new("CMULoadoutSquadRifleman", "Marksman", 11, "USCM"),
                // Saved while playing a UPP platoon: swapped for the closest match for this USCM player.
                new("CMULoadoutSquadRifleman", "Night raid", 17, "UPP"),
                new("CMULoadoutPlatoonCorpsman", "Field medic", 22, "USCM"),
            },
            new List<string> { "CMULoadoutSquadRifleman", "CMULoadoutGeneral" },
            _timing.CurTime + TimeSpan.FromSeconds(18),
            6,
            "USCM",
            new List<CMUPublicLoadoutSummary>
            {
                new(-1, "CMULoadoutSquadRifleman", "USCM Default Rifleman", 65, string.Empty, "USCM", isDefault: true),
                new(1, "CMULoadoutSquadRifleman", "Point man", 18, "Cpl. Dana Reyes", "USCM"),
                new(2, "CMULoadoutSquadRifleman", "Smoke and shotgun", 15, "PFC. Hudson", "USCM"),
            }));
        window.SetViewing("CMULoadoutSquadRifleman", "Breacher");
        if (search != null)
            window.Search(search);

        return window;
    }

    private BaseWindow CreateLoadoutViewerPreview(bool swapped = false, bool preview = false, bool shared = false, bool editing = false, bool parts = false)
    {
        var window = new CMULoadoutViewerWindow();
        window.SetVendor(PreviewVendor());
        var loadout = new CMUSavedLoadout
        {
            Category = "CMULoadoutSquadRifleman",
            Name = swapped ? "Night raid" : "Breacher",
            Note = swapped ? null : "Bring extra C4 and stay behind the point man",
            Faction = swapped ? "UPP" : "USCM",
            Slots =
            {
                ["jumpsuit"] = new CMULoadoutItem { Proto = "CMJumpsuitMarineRTO" },
                ["outerClothing"] = new CMULoadoutItem { Proto = "CMArmorM3Light" },
                ["head"] = new CMULoadoutItem { Proto = "ArmorHelmetM10" },
                ["gloves"] = new CMULoadoutItem { Proto = "CMHandsBlackMarine" },
                ["shoes"] = new CMULoadoutItem { Proto = "CMBootsBlack" },
                ["belt"] = new CMULoadoutItem { Proto = "CMBeltMarine" },
                ["suitstorage"] = new CMULoadoutItem
                {
                    Proto = "RMCWeaponRifleL42A",
                    Contents = !swapped
                        ? null
                        : new List<CMULoadoutItem>
                        {
                            new() { Proto = "RMCMagazineRifleL42A", Container = "gun_magazine" },
                            new() { Proto = "RMCAttachmentBipod", Container = "rmc-aslot-underbarrel" },
                        },
                },
                ["pocket1"] = new CMULoadoutItem { Proto = "RMCPouchFirstAidInjectors" },
                ["back"] = new CMULoadoutItem
                {
                    Proto = "CMBackpackMarine",
                    Contents = new List<CMULoadoutItem>
                    {
                        new() { Proto = "CMEntrenchingTool", Container = "storagebase" },
                        new() { Proto = "CMGrenadeHighExplosive", Container = "storagebase" },
                        new() { Proto = "CMGrenadeHighExplosive", Container = "storagebase" },
                        new() { Proto = "CMGrenadeHighExplosive", Container = "storagebase" },
                        new() { Proto = "CMPillCanisterKelotane", Container = "storagebase", Filled = true },
                        new() { Proto = "CMFlare", Container = "storagebase" },
                        new() { Proto = "CMCrowbar", Container = "storagebase" },
                    },
                },
            },
        };

        var stock = new CMULoadoutStock(swapped ? 16 : 13, 16, swapped
            ? new Dictionary<string, CMULoadoutSwap>
            {
                ["ArmorHelmetM10"] = new("AU14CamoM10Helmet", new List<string> { "AU14CamoM10Helmet" }),
                ["RMCWeaponRifleL42A"] = new("RMCWeaponRifleM54C", new List<string> { "RMCWeaponRifleM54C" }, true),
                ["RMCMagazineRifleL42A"] = new("CMMagazineRifleM54C",
                    new List<string> { "CMMagazineRifleM54C", "CMMagazineRifleM54CExt", "CMMagazineRifleM54CAP" }),
                ["RMCAttachmentBipod"] = new(null, new List<string> { "RMCAttachmentLaserSight" }),
                ["CMBackpackMarine"] = new("RuMCUPPNavalInfantryBackpack",
                    new List<string> { "RuMCUPPNavalInfantryBackpack", "RuMCUPPNavalInfantryBackpackBig", "RuMCUPPNavalInfantrySatchel" }, true),
            }
            : null,
            swapped
                ? null
                : new Dictionary<int, CMULoadoutShortage>
                {
                    [4] = CMULoadoutShortage.OutOfStock,
                    [9] = CMULoadoutShortage.Points,
                    [10] = CMULoadoutShortage.Points,
                },
            new List<CMULoadoutCost> { new(null, 18, 45) });

        if (preview)
            window.SetPreview(loadout, "Hudson");
        else if (shared)
            window.SetPublicLoadout(1, "Cpl. Dana Reyes", loadout, stock);
        else
            window.SetLoadout(loadout, !swapped, stock);

        if (!preview)
        {
            if (editing)
                window.SetEditing(true);

            if (parts)
                window.ShowReplacements("RMCMagazineRifleL42A", "suitstorage");
            else if (swapped)
                window.ShowReplacements("CMBackpackMarine");
        }

        window.SetNextPrint(_timing.CurTime + TimeSpan.FromSeconds(18));
        return window;
    }
}
