using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Content.Client.CMU14.Vendors.Loadouts;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Administration.Managers;
using Content.Server.CMU14.Vendors.Loadouts;
using Content.Server.CMU14.Round;
using Content.Server.Database;
using Content.Server.EUI;
using Content.Server.Mind;
using Content.Server.Roles;
using Content.Shared.Administration;
using Content.Shared.CMU14.util;
using Content.Shared.CMU14.Vendors.Loadouts;
using Content.Shared.Paper;
using Content.Shared.Storage;
using Content.Shared.UserInterface;
using Robust.Client.UserInterface;
using Robust.Server.Console;
using Robust.Server.GameObjects;
using Robust.UnitTesting;
using Robust.Shared.GameObjects;
using Robust.Shared.Log;
using Robust.Shared.Network;
using CMULoadoutAdminEui = Content.Server.CMU14.Vendors.Loadouts.CMULoadoutAdminEui;

namespace Content.IntegrationTests.CMU14.Vendors;

/// <summary>
///     The vendor end to end, through its real UI messages from a connected client: changing saved loadouts without wearing them,
///     sharing them, freeing them, and the admin window.
/// </summary>
public sealed class CMULoadoutUiTest : InteractionTest
{
    private const string Category = "CMULoadoutGeneral";
    private const string Rifleman = "CMULoadoutSquadRifleman";

    protected override string PlayerPrototype => "CMULoadoutUiTestMob";

    [TestPrototypes]
    private const string Prototypes = """
        - type: entity
          parent: InteractionTestMob
          id: CMULoadoutUiTestMob
          components:
          - type: Inventory
            templateId: human
          - type: Hands
            hands:
              hand_right:
                location: Right
              hand_left:
                location: Left
            sortedHands:
            - hand_right
            - hand_left
          - type: ContainerContainer

        - type: entity
          id: CMULoadoutEditTestStock
          components:
          - type: Transform
          - type: CMAutomatedVendor
            sections:
            - name: Stock
              entries:
              - id: CMBootsBlack

        - type: entity
          id: CMULoadoutUiTestVendor
          components:
          - type: Transform
          - type: CMULoadoutVendor
            requireOwnId: false
            categories:
            - CMULoadoutGeneral
            - CMULoadoutSquadRifleman
          - type: UserInterface
            interfaces:
              enum.CMULoadoutVendorUi.Key:
                type: CMULoadoutVendorBui

        - type: entity
          parent: CMULoadoutUiTestVendor
          id: CMULoadoutUiTestVendorFree
          components:
          - type: CMULoadoutVendor
            economy: Free
        """;

    /// <summary>The test player's saved loadouts once read from the database, emptied of any from other tests.</summary>
    private async Task<CMUSavedLoadoutList> LoadSaved()
    {
        var storage = SEntMan.System<CMULoadoutStorageSystem>();
        var loaded = false;
        await Server.WaitPost(() => storage.EnsureLoaded(ServerSession!.UserId, ok => loaded = ok));
        for (var i = 0; i < 100 && !loaded; i++)
        {
            await RunTicks(5);
        }

        CMUSavedLoadoutList? saved = null;
        await Server.WaitPost(() => storage.TryGetLoadouts(ServerSession!.UserId, out saved));
        Assert.That(saved, Is.Not.Null, "saved loadouts never loaded");
        saved.Loadouts.Clear();
        return saved;
    }

    private static CMUSavedLoadout Kit()
    {
        return new CMUSavedLoadout
        {
            Category = Category,
            Name = "Breacher",
            Slots =
            {
                ["shoes"] = new CMULoadoutItem { Proto = "CMBootsBlack" },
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
    }

    [Test]
    public async Task LoadoutsCanBeChangedWithoutWearingThem()
    {
        var vendors = SEntMan.System<CMULoadoutVendorSystem>();
        var vendorNet = await SpawnTarget("CMULoadoutUiTestVendor", PlayerCoords);

        var saved = await LoadSaved();
        var kit = Kit();
        await Server.WaitAssertion(() =>
        {
            saved.Loadouts.Add(kit);
            SEntMan.System<UserInterfaceSystem>().OpenUi(ToServer(vendorNet), CMULoadoutVendorUi.Key, SPlayer);
        });
        await RunTicks(15);

        // Only boots are stocked: the case and a list of the rest, bag contents included, are handed over.
        var stock = await SpawnEntity("CMULoadoutEditTestStock", SEntMan.GetCoordinates(PlayerCoords));
        await Send(new CMULoadoutVendorPrintMsg(Category, "Breacher"));
        await Server.WaitAssertion(() =>
        {
            var held = HandSys.EnumerateHeld(SPlayer).ToList();
            Assert.That(held, Has.Count.EqualTo(2));
            var list = held.Single(SEntMan.HasComponent<PaperComponent>);
            var lines = SEntMan.GetComponent<PaperComponent>(list).Content.Split('\n').Where(l => l.StartsWith('•')).ToList();
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(list).EntityName, Is.EqualTo("Breacher shortage list"));
            Assert.That(lines, Has.Count.EqualTo(2));
            var content = SEntMan.GetComponent<PaperComponent>(list).Content;
            Assert.That(Robust.Shared.Utility.FormattedMessage.ValidMarkup(content), Is.True, content);
            TestContext.Out.WriteLine(content);
            Assert.That(lines[0], Does.EndWith(" x1"));
            Assert.That(lines[1], Does.EndWith("crowbar x2"));
            SEntMan.DeleteEntity(stock);
        });
        await Send(new CMULoadoutVendorSetPublicMsg(Category, "Breacher", true));

        // Boots 0, backpack 1, crowbars 2 and 3.
        await Send(new CMULoadoutVendorNoteMsg(Category, "Breacher", "  Bring\n extra   C4 "));
        await Server.WaitAssertion(() =>
        {
            Assert.That(kit.Note, Is.EqualTo("Bring extra C4"));
            Assert.That(vendors.PublicLoadouts.Single().Loadout.Note, Is.EqualTo("Bring extra C4"), "the shared copy is updated");
        });

        // The copy goes under the other role with its note, and shares nothing with the first.
        await Send(new CMULoadoutVendorDuplicateMsg(Category, "Breacher", Rifleman, "Breacher"));
        await Send(new CMULoadoutVendorDuplicateMsg(Category, "Breacher", Category, "Breacher"));
        await Send(new CMULoadoutVendorDuplicateMsg(Category, "Breacher", "CMULoadoutNurse", "Not here"));

        // Pinned kits are ordered apart from the rest, and copies aren't pinned.
        await Send(new CMULoadoutVendorPinMsg(Category, "Breacher (2)", true));
        await Send(new CMULoadoutVendorMoveMsg(Category, "Breacher (2)", true));
        await Send(new CMULoadoutVendorMoveMsg(Category, "Breacher", false));
        await Server.WaitAssertion(() =>
        {
            Assert.That(saved.Loadouts.Where(l => l.Pinned).Select(l => l.Name), Is.EqualTo(new[] { "Breacher (2)" }));
            Assert.That(saved.Loadouts.Select(l => l.Name), Is.EqualTo(new[] { "Breacher", "Breacher", "Breacher (2)" }));
        });
        await Send(new CMULoadoutVendorDuplicateMsg(Category, "Breacher (2)", Category, "Copy"));
        await Send(new CMULoadoutVendorPinMsg(Category, "Breacher", true));
        await Send(new CMULoadoutVendorMoveMsg(Category, "Breacher", false));
        await Server.WaitAssertion(() =>
        {
            Assert.That(saved.Loadouts.Select(l => (l.Name, l.Pinned)),
                Is.EqualTo(new[] { ("Breacher (2)", true), ("Breacher", false), ("Breacher", true), ("Copy", false) }));
        });
        await Send(new CMULoadoutVendorMoveMsg(Category, "Breacher", true));
        await Send(new CMULoadoutVendorPinMsg(Category, "Breacher", false));
        await Send(new CMULoadoutVendorPinMsg(Category, "Breacher (2)", false));
        await Send(new CMULoadoutVendorDeleteMsg(Category, "Copy"));

        // The second is sent from a view that is out of date, and places outside the kit are refused.
        await Send(new CMULoadoutVendorRemoveItemMsg(Category, "Breacher", 4, 3));
        await Send(new CMULoadoutVendorRemoveItemMsg(Category, "Breacher", 4, 1));
        await Send(new CMULoadoutVendorRemoveItemMsg(Category, "Breacher", 3, 3));
        await Send(new CMULoadoutVendorRemoveItemMsg(Category, "Breacher", 3, -1));
        await Server.WaitAssertion(() =>
        {
            Assert.That(kit.Flatten().Select(i => i.Proto), Is.EqualTo(new[] { "CMBootsBlack", "CMBackpackMarine", "CMCrowbar" }));
            Assert.That(vendors.PublicLoadouts.Single().Loadout.CountItems(), Is.EqualTo(3));
            Assert.That(saved.Loadouts.Select(l => (l.Category, l.Name)),
                Is.EqualTo(new[] { (Category, "Breacher"), (Rifleman, "Breacher"), (Category, "Breacher (2)") }));
            var copy = saved.Loadouts[1];
            Assert.That(copy.CountItems(), Is.EqualTo(4));
            Assert.That(copy.Note, Is.EqualTo("Bring extra C4"));
        });

        // The backpack goes with what is in it; the boots are then all that's left, so they stay.
        await Send(new CMULoadoutVendorRemoveItemMsg(Category, "Breacher", 3, 1));
        await Send(new CMULoadoutVendorRemoveItemMsg(Category, "Breacher", 1, 0));
        await Send(new CMULoadoutVendorNoteMsg(Category, "Breacher", " "));
        await Server.WaitAssertion(() =>
        {
            Assert.That(kit.Flatten().Select(i => i.Proto), Is.EqualTo(new[] { "CMBootsBlack" }));
            Assert.That(kit.Note, Is.Null);
        });

        // Importing lists a player's kits to pick from, here their own, and saves one once it is confirmed.
        await Server.WaitPost(() => saved.Loadouts[0].Pinned = true);
        await Send(new CMULoadoutVendorImportMsg(ServerSession.Name));
        CMULoadoutVendorUserComponent? user = null;
        for (var i = 0; i < 100 && user?.ImportList == null; i++)
        {
            await RunTicks(5);
            await Server.WaitPost(() => user = SEntMan.GetComponent<CMULoadoutVendorUserComponent>(SPlayer));
        }

        await Server.WaitAssertion(() => Assert.That(user!.ImportList!.Loadouts.Select(l => l.Name), Is.EqualTo(saved.Loadouts.Select(l => l.Name))));
        await Send(new CMULoadoutVendorImportPickMsg(Category, "Not theirs"));
        await Server.WaitAssertion(() => Assert.That(user!.PendingImport, Is.Null));
        var before = saved.Loadouts.Count;
        await Send(new CMULoadoutVendorImportPickMsg(Rifleman, "Breacher"));
        await Server.WaitAssertion(() => Assert.That(saved.Loadouts, Has.Count.EqualTo(before), "only shown so far"));
        await Send(new CMULoadoutVendorImportConfirmMsg());
        await Server.WaitAssertion(() =>
        {
            var imported = saved.Loadouts.Last();
            Assert.That((imported.Category, imported.Name, imported.Pinned), Is.EqualTo((Rifleman, "Breacher (2)", false)));
            Assert.That(imported.CountItems(), Is.EqualTo(4));
        });

        async Task Send(BoundUserInterfaceMessage message)
        {
            await SendBui(CMULoadoutVendorUi.Key, message, vendorNet);
            await RunTicks(5);
        }
    }

    [Test]
    public async Task AdminGhostsNeedNoId()
    {
        await Server.WaitAssertion(() =>
        {
            var coordinates = SEntMan.GetCoordinates(PlayerCoords);
            var ghost = SEntMan.SpawnEntity("RMCAdminObserver", coordinates);
            Server.PlayerMan.SetAttachedEntity(ServerSession, ghost);
            foreach (var id in new[] { "CMULoadoutVendorGOVFOR", "CMULoadoutVendorOPFOR" })
            {
                var vendor = SEntMan.SpawnEntity(id, coordinates);
                SEntMan.RemoveComponent<Content.Server.Power.Components.ApcPowerReceiverComponent>(vendor); // No power here.
                Assert.That(CanOpen(vendor, ghost), Is.True, id);
                Assert.That(CanOpen(vendor, SPlayer), Is.False, id);

                // With nothing to buy from, it still comes out whole.
                var result = SEntMan.System<CMULoadoutBuilderSystem>()
                    .Print(ghost, vendor, Kit(), SEntMan.GetComponent<CMULoadoutVendorComponent>(vendor));
                Assert.That(result.Kit, Is.Not.Null, id);
                Assert.That(result.Unavailable, Is.Empty, id);
            }
        });

        bool CanOpen(EntityUid vendor, EntityUid user)
        {
            var attempt = new ActivatableUIOpenAttemptEvent(user, true);
            SEntMan.EventBus.RaiseLocalEvent(vendor, attempt);
            return !attempt.Cancelled;
        }
    }

    [Test]
    public async Task PublicLoadoutsCanBeSharedCopiedAndPrinted()
    {
        var vendors = SEntMan.System<CMULoadoutVendorSystem>();
        var userId = ServerSession!.UserId;
        var vendorNet = await SpawnTarget("CMULoadoutUiTestVendorFree", PlayerCoords);
        var vendor = ToServer(vendorNet);

        var saved = await LoadSaved();
        await Server.WaitPost(() =>
        {
            saved.Loadouts.Add(Kit("Breacher", null, "CMBootsBlack"));
            SEntMan.System<UserInterfaceSystem>().OpenUi(vendor, CMULoadoutVendorUi.Key, SPlayer);
        });
        await RunTicks(15);

        // Making one's own loadout public lists a copy under the player; private again takes it away.
        await SendBui(CMULoadoutVendorUi.Key, new CMULoadoutVendorSetPublicMsg(Category, "Breacher", true), vendorNet);
        await RunTicks(5);
        await Server.WaitAssertion(() =>
        {
            var mine = vendors.PublicLoadouts.Single();
            Assert.That(mine.Owner, Is.EqualTo(userId));
            Assert.That(mine.Loadout.Name, Is.EqualTo("Breacher"));
            Assert.That(mine.Loadout, Is.Not.SameAs(saved.Loadouts[0]), "the public kit is a copy");
        });

        // Renaming a public loadout renames what's shared, keeping its place in the list.
        var sharedId = 0;
        await Server.WaitPost(() => sharedId = vendors.PublicLoadouts.Single().Id);
        await SendBui(CMULoadoutVendorUi.Key, new CMULoadoutVendorRenameMsg(Category, "Breacher", "Point man"), vendorNet);
        await RunTicks(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(saved.Loadouts[0].Name, Is.EqualTo("Point man"));
            Assert.That(vendors.PublicLoadouts.Single().Id, Is.EqualTo(sharedId));
            Assert.That(vendors.PublicLoadouts.Single().Loadout.Name, Is.EqualTo("Point man"));
        });

        // Someone who has changed sides since sharing it takes it with them.
        await Server.WaitPost(() =>
        {
            vendors.PublicLoadouts.Single().Side = "OPFOR";
            SEntMan.EnsureComponent<Content.Shared._RMC14.Marines.MarineComponent>(SPlayer).Faction = "govfor";
        });
        await SendBui(CMULoadoutVendorUi.Key, new CMULoadoutVendorNoteMsg(Category, "Point man", "Changed"), vendorNet);
        await RunTicks(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(vendors.PublicLoadouts.Single().Side, Is.EqualTo("GOVFOR"));
            SEntMan.RemoveComponent<Content.Shared._RMC14.Marines.MarineComponent>(SPlayer);
        });

        await SendBui(CMULoadoutVendorUi.Key, new CMULoadoutVendorRenameMsg(Category, "Point man", "Breacher"), vendorNet);
        await SendBui(CMULoadoutVendorUi.Key, new CMULoadoutVendorSetPublicMsg(Category, "Breacher", false), vendorNet);
        await RunTicks(5);
        await Server.WaitAssertion(() => Assert.That(vendors.PublicLoadouts, Is.Empty));

        // An admin block takes down what's shared and refuses more until lifted.
        await SendBui(CMULoadoutVendorUi.Key, new CMULoadoutVendorSetPublicMsg(Category, "Breacher", true), vendorNet);
        await RunTicks(5);
        await Server.WaitAssertion(() => Assert.That(vendors.SetSharingBlocked(userId, true, "Reyes99"), Is.EqualTo(1)));
        await SendBui(CMULoadoutVendorUi.Key, new CMULoadoutVendorSetPublicMsg(Category, "Breacher", true), vendorNet);
        await RunTicks(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(vendors.PublicLoadouts, Is.Empty);
            vendors.SetSharingBlocked(userId, false, "Reyes99");
        });

        // Deleting a public loadout takes it off the list too.
        await SendBui(CMULoadoutVendorUi.Key, new CMULoadoutVendorSetPublicMsg(Category, "Breacher", true), vendorNet);
        await RunTicks(5);
        await SendBui(CMULoadoutVendorUi.Key, new CMULoadoutVendorDeleteMsg(Category, "Breacher"), vendorNet);
        await RunTicks(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(vendors.PublicLoadouts, Is.Empty);
            saved.Loadouts.Add(Kit("Breacher", null, "CMBootsBlack"));
        });

        // Two kits from another player: one shared with everyone, one only with OPFOR's side.
        var other = new NetUserId(Guid.NewGuid());
        int pointMan = 0, nightRaid = 0;
        await Server.WaitPost(() =>
        {
            pointMan = vendors.MakePublic(other, "Cpl. Reyes", Kit("Breacher", null, "CMHandsBlackMarine"));
            nightRaid = vendors.MakePublic(other, "Cpl. Reyes", Kit("Night raid", "UPP", "CMBootsBlack"), side: "OPFOR");
        });

        // An admin can take one down; the owner's saved loadouts aren't touched.
        await Server.WaitAssertion(() =>
        {
            var extra = vendors.MakePublic(other, "Cpl. Reyes", Kit("Spare", null, "CMBootsBlack"));
            Assert.That(vendors.RemovePublic(extra)?.Loadout.Name, Is.EqualTo("Spare"));
            Assert.That(vendors.RemovePublic(extra), Is.Null);
            Assert.That(vendors.PublicLoadouts.Select(p => p.Id), Is.EquivalentTo(new[] { pointMan, nightRaid }));
        });

        // A copy keeps its tab and gets a free name beside the player's own Breacher.
        await SendBui(CMULoadoutVendorUi.Key, new CMULoadoutVendorPublicCopyMsg(pointMan), vendorNet);
        await RunTicks(5);
        await Server.WaitAssertion(() =>
        {
            var copy = saved.Loadouts.Single(l => l.Name == "Breacher (2)");
            Assert.That(copy.Category, Is.EqualTo(Category));
            Assert.That(copy.Slots["shoes"].Proto, Is.EqualTo("CMHandsBlackMarine"));
        });

        // The other side's kit can't be copied or printed.
        await SendBui(CMULoadoutVendorUi.Key, new CMULoadoutVendorPublicCopyMsg(nightRaid), vendorNet);
        await SendBui(CMULoadoutVendorUi.Key, new CMULoadoutVendorPublicPrintMsg(nightRaid), vendorNet);
        await RunTicks(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(saved.Loadouts, Has.Count.EqualTo(2));
            Assert.That(SEntMan.GetComponentOrNull<CMULoadoutVendorUserComponent>(SPlayer)?.NextPrint ?? TimeSpan.Zero,
                Is.EqualTo(TimeSpan.Zero), "a refused print starts no cooldown");
        });

        // Printing another player's kit goes through the normal print, cooldown and all.
        await SendBui(CMULoadoutVendorUi.Key, new CMULoadoutVendorPublicPrintMsg(pointMan), vendorNet);
        await RunTicks(5);
        var kit = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<CMULoadoutVendorUserComponent>(SPlayer).NextPrint, Is.GreaterThan(TimeSpan.Zero));

            // The kit comes as a case, handed to them.
            kit = HandSys.EnumerateHeld(SPlayer)
                .FirstOrDefault(i => SEntMan.GetComponent<MetaDataComponent>(i).EntityPrototype?.ID == "CMULoadoutKitCase");
            Assert.That(kit.IsValid(), Is.True, "no case was handed over");
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(kit).EntityName, Is.EqualTo($"Breacher kit ({SEntMan.GetComponent<MetaDataComponent>(SPlayer).EntityName})"));
        });
        await RunTicks(5);

        // The case stays once the last item is out.
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(kit), Is.True);
            var gloves = SEntMan.GetComponent<StorageComponent>(kit).Container.ContainedEntities.Single();
            Assert.That(HandSys.TryPickupAnyHand(SPlayer, gloves), Is.True);
        });
        await RunTicks(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(kit), Is.False, "the empty case disappeared");
            Assert.That(HandSys.IsHolding(SPlayer, kit), Is.True);
            Assert.That(HandSys.EnumerateHeld(SPlayer).Select(i => SEntMan.GetComponent<MetaDataComponent>(i).EntityPrototype?.ID),
                Does.Contain("CMHandsBlackMarine"));
        });
    }

    /// <summary>
    ///     Default kits can be copied and printed like shared ones, but only by the platoon they are for and at a vendor with their role.
    /// </summary>
    [Test]
    public async Task DefaultKitsCanBeCopiedAndPrinted()
    {
        var vendorNet = await SpawnTarget("CMULoadoutUiTestVendorFree", PlayerCoords);
        var saved = await LoadSaved();
        var platoons = SEntMan.System<PlatoonSpawnRuleSystem>();
        var before = platoons.SelectedGovforPlatoon;
        var kits = Server.ProtoMan.EnumeratePrototypes<CMUDefaultLoadoutPrototype>().ToList();
        await Server.WaitPost(() =>
        {
            var minds = SEntMan.System<MindSystem>();
            if (!minds.TryGetMind(SPlayer, out var mind, out _))
            {
                mind = minds.CreateMind(ServerSession!.UserId);
                minds.TransferTo(mind, SPlayer);
            }

            SEntMan.System<RoleSystem>().MindAddJobRole(mind, silent: true, jobPrototype: "AU14JobGOVFORSquadRifleman");
        });
        await RunTicks(5);
        await Server.WaitPost(() => SEntMan.System<UserInterfaceSystem>().OpenUi(ToServer(vendorNet), CMULoadoutVendorUi.Key, SPlayer));
        await RunTicks(5);

        async Task UseAllAs(string platoon, bool print = true)
        {
            await Server.WaitPost(() => platoons.SelectedGovforPlatoon = Server.ProtoMan.Index<PlatoonPrototype>(platoon));
            for (var id = -1; id >= -kits.Count; id--)
            {
                await SendBui(CMULoadoutVendorUi.Key, new CMULoadoutVendorPublicSelectMsg(id), vendorNet);
                await SendBui(CMULoadoutVendorUi.Key, new CMULoadoutVendorPublicCopyMsg(id), vendorNet);
                if (print)
                    await SendBui(CMULoadoutVendorUi.Key, new CMULoadoutVendorPublicPrintMsg(id), vendorNet);
            }

            await RunTicks(5);
        }

        // Also for a platoon whose ID isn't all capitals.
        await UseAllAs("ProdigySF", print: false);
        Assert.That(saved.Loadouts.Select(l => l.Faction), Is.EqualTo(new[] { "PRODIGYSF" }), "another platoon's kits could be copied");
        await Server.WaitPost(saved.Loadouts.Clear);

        await UseAllAs("USCM");
        await Server.WaitPost(() => platoons.SelectedGovforPlatoon = before);
        await Server.WaitAssertion(() =>
        {
            var copy = saved.Loadouts.SingleOrDefault();
            Assert.That(copy, Is.Not.Null, "no copy was saved");
            var kit = kits.Single(k => Loc.GetString(k.Name) == copy!.Name);
            foreach (var noted in kits.Where(k => k.Note != null))
            {
                Assert.That(Loc.GetString(noted.Note!.Value), Has.Length.LessThanOrEqualTo(CMULoadoutSlots.MaxNoteLength), noted.ID);
            }

            Assert.That(copy!.Category, Is.EqualTo(kit.Category.Id));
            Assert.That(copy.Slots["jumpsuit"], Is.Not.SameAs(kit.Slots["jumpsuit"]), "changing the copy would change the default kit");
            Assert.That(SEntMan.System<CMULoadoutVendorSystem>().PublicLoadouts, Is.Empty);
            // Printing was tried with every platoon's, and only one goes through before the wait.
            var printed = HandSys.EnumerateHeld(SPlayer)
                .Select(i => SEntMan.GetComponent<MetaDataComponent>(i))
                .Single(m => m.EntityPrototype?.ID == "CMULoadoutKitCase");
            Assert.That(printed.EntityName, Does.Contain(copy.Name), "another platoon's kit was printed");
        });
    }

    private static CMUSavedLoadout Kit(string name, string? faction, string shoes)
    {
        return new CMUSavedLoadout
        {
            Category = Category,
            Name = name,
            Faction = faction,
            Slots = { ["shoes"] = new CMULoadoutItem { Proto = shoes } },
        };
    }

    /// <summary>The admin window lists what is public and what a player has saved, and why a loadout may look lost.</summary>
    [Test]
    public async Task AdminWindowListsAndModerates()
    {
        var saved = await LoadSaved();
        var vendors = SEntMan.System<CMULoadoutVendorSystem>();
        var admin = Server.ResolveDependency<IAdminManager>();
        var player = new CMULoadoutAdminPlayer(ServerSession!.UserId, ServerSession.Name);
        CMULoadoutAdminEui eui = null;

        await Server.WaitPost(() =>
        {
            var breacher = Kit();
            breacher.Note = "bring extra C4";
            breacher.Slots["back"].Contents!.Add(new CMULoadoutItem { Proto = "CMULoadoutNoSuchItem" });
            saved.Loadouts.Add(breacher);
            saved.Loadouts.Add(new CMUSavedLoadout
            {
                Category = "CMULoadoutNoSuchRole",
                Name = "Old kit",
                Slots = { ["shoes"] = new CMULoadoutItem { Proto = "CMBootsBlack" } },
            });
            vendors.MakePublic(player.User, "Cpl. Reyes", breacher, username: player.Username);

            if (!admin.HasAdminFlag(ServerSession, AdminFlags.Moderator))
                admin.PromoteHost(ServerSession);
        });
        await RunTicks(5);

        await Server.WaitPost(() =>
        {
            eui = new CMULoadoutAdminEui();
            Server.ResolveDependency<EuiManager>().OpenEui(eui, ServerSession);
            eui.Lookup(player.Username);
        });
        for (var i = 0; i < 100 && State().Player == null; i++)
        {
            await RunTicks(5);
        }

        await Server.WaitAssertion(() =>
        {
            var state = State();
            Assert.That(state.Player, Is.EqualTo(player));
            Assert.That(state.Shared.Single().Character, Is.EqualTo("Cpl. Reyes"));
            Assert.That(state.Shared.Single().Note, Is.EqualTo("bring extra C4"));
            Assert.That(state.Saved.Select(e => (e.Loadout.Name, e.Loadout.Public, e.GoneItems)),
                Is.EqualTo(new[] { ("Breacher", true, 1), ("Old kit", false, 0) }));
        });

        // It reaches the client, and VIEW opens the kit there.
        await Server.WaitPost(() =>
        {
            eui.HandleMessage(new CMULoadoutAdminSelectMsg(0, Category, "Breacher"));
            Server.ResolveDependency<IServerConsoleHost>().ExecuteCommand(ServerSession, "loadoutadmin");
        });
        await RunTicks(10);
        await Client.WaitAssertion(() =>
        {
            var windows = Client.ResolveDependency<IUserInterfaceManager>().WindowRoot.Children;
            Assert.That(windows.OfType<CMULoadoutAdminWindow>().Count(), Is.EqualTo(2), "one opened here, one by the command");
            Assert.That(windows.OfType<CMULoadoutViewerWindow>().Single().Title, Does.Contain("Breacher"));
        });

        await Server.WaitAssertion(() =>
        {
            // Only someone the window showed can be blocked, as the name in the log comes from the client.
            eui.HandleMessage(new CMULoadoutAdminBlockMsg(player with { Username = "Somebody" }, true));
            Assert.That(vendors.SharingBlocked, Is.Empty);

            eui.HandleMessage(new CMULoadoutAdminRemoveMsg(State().Shared.Single().Id));
            Assert.That(vendors.PublicLoadouts, Is.Empty);

            vendors.MakePublic(player.User, "Cpl. Reyes", saved.Loadouts[0], username: player.Username);
            eui.HandleMessage(new CMULoadoutAdminBlockMsg(player, true));
            Assert.That(vendors.PublicLoadouts, Is.Empty);
            Assert.That(State().Blocked.Single(), Is.EqualTo(player));
            eui.HandleMessage(new CMULoadoutAdminBlockMsg(player, false));
            Assert.That(vendors.SharingBlocked, Is.Empty);

            // The saved kits are left alone, and losing the rank closes it.
            Assert.That(saved.Loadouts, Has.Count.EqualTo(2));
            admin.DeAdmin(ServerSession);
            Assert.That(eui.IsShutDown, Is.True);
            admin.ReAdmin(ServerSession);
        });

        CMULoadoutAdminEuiState State()
        {
            return (CMULoadoutAdminEuiState) eui.GetNewState();
        }
    }

    /// <summary>Saved loadouts are only in memory while a vendor is open, and a change still being written isn't lost.</summary>
    [Test]
    public async Task SavedLoadoutsAreFreedWhenTheVendorCloses()
    {
        var saved = await LoadSaved();
        var storage = SEntMan.System<CMULoadoutStorageSystem>();
        var ui = SEntMan.System<UserInterfaceSystem>();
        var user = ServerSession!.UserId;
        var first = ToServer(await SpawnTarget("CMULoadoutUiTestVendorFree", PlayerCoords));
        var second = ToServer(await SpawnTarget("CMULoadoutUiTestVendorFree", PlayerCoords));
        var field = typeof(CMULoadoutStorageSystem).GetField("_db", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var real = field.GetValue(storage);
        var db = DispatchProxy.Create<IServerDbManager, SlowDb>();
        var slow = (SlowDb) (object) db;

        try
        {
            await Server.WaitAssertion(() =>
            {
                ui.OpenUi(first, CMULoadoutVendorUi.Key, SPlayer);
                ui.OpenUi(second, CMULoadoutVendorUi.Key, SPlayer);
                ui.CloseUi(first, CMULoadoutVendorUi.Key, SPlayer);
                Assert.That(Loaded(), Is.True, "the other vendor still needs them");

                field.SetValue(storage, db);
                saved.Loadouts.Add(Kit("Unwritten", null, "CMBootsBlack"));
                storage.Save(user);
                ui.CloseUi(second, CMULoadoutVendorUi.Key, SPlayer);
                Assert.That(Loaded(), Is.False);

                // Opened again before the database has it: SlowDb throws if it is read.
                ui.OpenUi(first, CMULoadoutVendorUi.Key, SPlayer);
                Assert.That(storage.TryGetLoadouts(user, out var again), Is.True);
                Assert.That(again!.Loadouts.Single().Name, Is.EqualTo("Unwritten"));

                // Leaving the body closes it too.
                Server.PlayerMan.SetAttachedEntity(ServerSession, null);
                Assert.That(ui.IsUiOpen(first, CMULoadoutVendorUi.Key), Is.False);
                Assert.That(Loaded(), Is.False);
                slow.Writes.Single().Done.SetResult();
            });
            await RunTicks(5);
        }
        finally
        {
            await Server.WaitPost(() =>
            {
                field.SetValue(storage, real);
                Server.PlayerMan.SetAttachedEntity(ServerSession, SPlayer);
            });
        }

        bool Loaded()
        {
            return storage.TryGetLoadouts(user, out _);
        }
    }

    /// <summary>Saves go out one at a time, and what is under way or failed is written before the server closes its database.</summary>
    [Test]
    public async Task UnwrittenSavesAreFlushed()
    {
        var saved = await LoadSaved();
        var storage = SEntMan.System<CMULoadoutStorageSystem>();
        var user = ServerSession!.UserId;
        var field = typeof(CMULoadoutStorageSystem).GetField("_db", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var real = field.GetValue(storage);
        var db = DispatchProxy.Create<IServerDbManager, SlowDb>();
        var slow = (SlowDb) (object) db;
        var level = Server.CfgMan.GetCVar(RTCVars.FailureLogLevel);

        try
        {
            await Server.WaitPost(() =>
            {
                field.SetValue(storage, db);
                Save("One");
                Save("Two");
                Save("Three");
            });
            Assert.That(slow.Writes, Has.Count.EqualTo(1), "the first is still being written");

            // Finishes while the server waits for it, then goes on to the newest and skips the one between.
            await Server.WaitAssertion(() =>
            {
                _ = Task.Run(async () =>
                {
                    await Task.Delay(100);
                    slow.Writes[0].Done.SetResult();
                    while (slow.Writes.Count < 2)
                    {
                        await Task.Delay(10);
                    }

                    slow.Writes[1].Done.SetResult();
                });
                storage.Flush();
                Assert.That(slow.Writes, Has.Count.EqualTo(2));
                Assert.That(Written(1), Is.EqualTo("Three"));
                storage.Flush();
                Assert.That(slow.Writes, Has.Count.EqualTo(2), "nothing is left to write");

                Server.CfgMan.SetCVar(RTCVars.FailureLogLevel, LogLevel.Fatal);
                Save("Four");
                slow.Writes[2].Done.SetException(new InvalidOperationException("The test database is down."));
            });
            await RunTicks(5);

            await Server.WaitAssertion(() =>
            {
                Assert.That(slow.Writes, Has.Count.EqualTo(3), "a failed write isn't tried again at once");
                _ = Task.Run(async () =>
                {
                    while (slow.Writes.Count < 4)
                    {
                        await Task.Delay(10);
                    }

                    slow.Writes[3].Done.SetResult();
                });
                storage.Flush();
                Assert.That(Written(3), Is.EqualTo("Four"));
            });
        }
        finally
        {
            await Server.WaitPost(() =>
            {
                field.SetValue(storage, real);
                Server.CfgMan.SetCVar(RTCVars.FailureLogLevel, level);
            });
        }

        string Written(int write)
        {
            return CMULoadoutStorageSystem.Deserialize(slow.Writes[write].Data).Loadouts.Single().Name;
        }

        void Save(string name)
        {
            saved.Loadouts.Clear();
            saved.Loadouts.Add(Kit(name, null, "CMBootsBlack"));
            storage.Save(user);
        }
    }

    /// <summary>A database whose loadout writes finish when the test says so.</summary>
    public class SlowDb : DispatchProxy
    {
        public readonly List<(byte[] Data, TaskCompletionSource Done)> Writes = new();

        protected override object Invoke(MethodInfo targetMethod, object[] args)
        {
            if (targetMethod?.Name != nameof(IServerDbManager.SetCmuSavedLoadoutsAsync))
                throw new NotSupportedException(targetMethod?.Name);

            var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            Writes.Add(((byte[]) args[1], done));
            return done.Task;
        }
    }
}
