using System.Linq;
using System.Numerics;
using Content.Client.CMU14.Vendors.Loadouts;
using Content.Client.UserInterface.ControlExtensions;
using Content.Client.UserInterface.Controls;
using Content.IntegrationTests.Fixtures;
using Content.Shared.CMU14.Vendors.Loadouts;
using Content.Shared.Inventory;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.CMU14.Vendors;

/// <summary>
///     The loadout vendor windows build, take data and lay out. Dynamic rows and markup only fail at runtime.
/// </summary>
[TestFixture, NonParallelizable]
public sealed class CMULoadoutVendorWindowsTest : GameTest
{
    private static readonly Vector2 WindowSize = new(700, 520);

    [Test]
    public async Task LoadoutWindowsBuildAndLayOut()
    {
        await Client.WaitAssertion(() =>
        {
            var vendor = new CMULoadoutVendorComponent
            {
                Categories = { "CMULoadoutGeneral", "CMULoadoutSquadRifleman" },
            };

            var window = new CMULoadoutVendorWindow();
            window.SetVendor(vendor);
            window.SetLoadouts(new CMULoadoutVendorListMsg(false, new List<CMULoadoutSummary>(), new List<string>(), TimeSpan.Zero));
            window.SetLoadouts(new CMULoadoutVendorListMsg(true,
                new List<CMULoadoutSummary>
                {
                    new("CMULoadoutSquadRifleman", "Breacher", 12),
                    new("CMULoadoutSquadRifleman", "Marksman", 9, pinned: true),
                    new("CMULoadoutGeneral", "Anything", 3),
                },
                new List<string> { "CMULoadoutSquadRifleman", "CMULoadoutGeneral" },
                TimeSpan.FromMinutes(5)));
            Layout(window);
            window.Search("mark");
            Layout(window);

            var loadout = new CMUSavedLoadout
            {
                Category = "CMULoadoutSquadRifleman",
                Name = "Breacher",
                Slots =
                {
                    ["shoes"] = new CMULoadoutItem { Proto = "CMBootsBlack" },
                    ["head"] = new CMULoadoutItem { Proto = "CMULoadoutVendorWindowsTestGone" },
                    ["back"] = new CMULoadoutItem
                    {
                        Proto = "CMBackpackMarine",
                        Contents = new List<CMULoadoutItem>
                        {
                            new() { Proto = "CMCrowbar", Container = "storagebase" },
                            new() { Proto = "CMCrowbar", Container = "storagebase" },
                        },
                    },
                },
            };

            var viewer = new CMULoadoutViewerWindow();
            viewer.SetVendor(vendor);
            viewer.SetLoadout(loadout);
            viewer.SetNextPrint(TimeSpan.FromMinutes(5));
            Layout(viewer);
            viewer.SetLoadout(loadout, stock: new CMULoadoutStock(1, 2, new Dictionary<string, CMULoadoutSwap>
            {
                ["CMBackpackMarine"] = new("CMSatchelMarine", new List<string> { "CMSatchelMarine", "RuMCUPPNavalInfantrySatchel" }, true),
                ["CMBootsBlack"] = new(null, new List<string> { "RMCBootsSPPBlack" }),
            }));
            viewer.ShowReplacements("CMBackpackMarine");
            Layout(viewer);
            Assert.That(viewer.Matches(new CMULoadoutSummary("CMULoadoutSquadRifleman", "Breacher", 0)), Is.True);
            Assert.That(viewer.Matches(new CMULoadoutSummary("CMULoadoutGeneral", "Breacher", 0)), Is.False);

            loadout.Note = "Bring extra C4";
            viewer.SetLoadout(loadout);
            Layout(viewer);
            viewer.SetEditing(true);
            Layout(viewer);

            // OVERWRITE pressed once stays that way while its loadout is shown, but never carries over to another.
            var overwrite = viewer.GetControlOfType<ConfirmButton>().First(b => b.Text == Loc.GetString("cmu-loadout-viewer-overwrite"));
            overwrite.IsConfirming = true;
            viewer.SetLoadout(loadout);
            Assert.That(overwrite.IsConfirming, Is.True);
            viewer.SetLoadout(new CMUSavedLoadout { Category = loadout.Category, Name = "Marksman" });
            Assert.That(overwrite.IsConfirming, Is.False);

            var theirs = window.ByRole(new List<CMULoadoutSummary>
            {
                new("CMULoadoutGeneral", "Anything", 3),
                new("CMULoadoutSquadRifleman", "Breacher", 12, "USCM"),
            });
            Assert.That(theirs.Select(l => l.Loadout.Name), Is.EqualTo(new[] { "Breacher", "Anything" }), "the open role comes first");
            Assert.That(theirs.Select(l => l.Role), Is.All.Not.Empty);
            Layout(new CMULoadoutImportWindow("Hudson", theirs));

            foreach (var mode in Enum.GetValues<CMULoadoutNameMode>())
            {
                Layout(new CMULoadoutNameWindow(mode, "Breacher", "Breacher", mode == CMULoadoutNameMode.Duplicate ? window.Roles() : null));
            }
        });
    }

    /// <summary>The figure wears what the vendors would issue, and is gone with the window.</summary>
    [Test]
    public async Task FigureWearsTheLoadout()
    {
        await Client.WaitAssertion(() =>
        {
            var figure = new CMULoadoutFigure(new CMUVendorTerminal());
            figure.Show(new CMUSavedLoadout
            {
                Slots =
                {
                    ["jumpsuit"] = new CMULoadoutItem { Proto = "JumpsuitMarine" },
                    ["back"] = new CMULoadoutItem { Proto = "CMBackpackMarine" },
                    ["suitstorage"] = new CMULoadoutItem { Proto = "RMCWeaponRifleL42A" },
                    ["head"] = new CMULoadoutItem { Proto = "CMULoadoutVendorWindowsTestGone" },
                    ["ears"] = new CMULoadoutItem { Proto = "CMScrewdriver" },
                    ["ears2"] = new CMULoadoutItem { Proto = "RMCM5CameraGear" },
                },
            }, new CMULoadoutStock(1, 1, new Dictionary<string, CMULoadoutSwap>
            {
                ["CMBackpackMarine"] = new("CMSatchelMarine", new List<string> { "CMSatchelMarine" }),
            }));
            Client.ResolveDependency<IUserInterfaceManager>().RootControl.AddChild(figure);
            figure.Dress();

            var dummy = figure.Dummy!.Value;
            var inventory = CEntMan.System<InventorySystem>();
            foreach (var (slot, proto) in new[] { ("jumpsuit", "JumpsuitMarine"), ("back", "CMSatchelMarine"), ("suitstorage", "RMCWeaponRifleL42A"), ("ears", "CMScrewdriver"), ("ears2", "RMCM5CameraGear") })
            {
                Assert.That(inventory.TryGetSlotEntity(dummy, slot, out var item), Is.True, slot);
                Assert.That(CEntMan.GetComponent<MetaDataComponent>(item!.Value).EntityPrototype?.ID, Is.EqualTo(proto));
            }

            Assert.That(inventory.TryGetSlotEntity(dummy, "head", out _), Is.False);
            figure.Orphan();
            Assert.That(CEntMan.Deleted(dummy), Is.True);
        });
    }

    /// <summary>The picture draws every default kit whole, on a normal screen, and leaves no entities behind.</summary>
    [Test]
    public async Task PictureDrawsWholeKits()
    {
        await Client.WaitAssertion(() =>
        {
            var screen = new Vector2(1920, 1080);
            var before = CEntMan.EntityCount;
            var picture = new CMULoadoutPictureWindow();
            foreach (var kit in CProtoMan.EnumeratePrototypes<CMUDefaultLoadoutPrototype>())
            {
                var loadout = new CMUSavedLoadout { Category = kit.Category, Name = kit.ID, Faction = kit.Platoon, Slots = kit.Slots };
                picture.Show(loadout, screen);
                Layout(picture);
                Assert.That(picture.DrawnItems, Is.GreaterThan(kit.Slots.Count), kit.ID);
                Assert.That(picture.Fits, kit.ID);
            }

            picture.Show(new CMUSavedLoadout { Slots = { ["head"] = new CMULoadoutItem { Proto = "CMULoadoutVendorWindowsTestGone" } } }, screen);
            Assert.That(picture.DrawnItems, Is.EqualTo(1), "an item that is gone still has its place");
            picture.OpenCentered();
            picture.Close();
            Assert.That(CEntMan.EntityCount, Is.EqualTo(before));
        });
    }

    /// <summary>
    ///     The terminal settings live in the CRT section of the options menu, whose markup only fails
    ///     when the menu is built: build it, as opening the menu does.
    /// </summary>
    [Test]
    public async Task OptionsMenuWithTerminalSettingsBuilds()
    {
        await Client.WaitAssertion(() =>
        {
            var menu = new Content.Client.Options.UI.OptionsMenu();
            Layout(menu);
            menu.Dispose();
        });
    }

    private static void Layout(Robust.Client.UserInterface.CustomControls.DefaultWindow window)
    {
        window.Contents.Measure(WindowSize);
        window.Contents.Arrange(UIBox2.FromDimensions(Vector2.Zero, WindowSize));
    }
}
