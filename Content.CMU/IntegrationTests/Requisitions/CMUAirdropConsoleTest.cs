using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server._RMC14.Requisitions;
using Content.Server.CMU14.Round;
using Content.Shared._RMC14.Crate;
using Content.Shared._RMC14.Requisitions;
using Content.Shared._RMC14.Requisitions.Components;
using Content.Shared.CMU14.Requisitions.Airdrop;
using Content.Shared.CMU14.util;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Item;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Storage.Components;
using Content.Shared.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.CMU14.Requisitions;

public sealed class CMUAirdropConsoleTest : GameTest
{
    // Spends the shared Govfor account and makes its own map.
    public override PoolSettings PoolSettings => new() { Connected = true, Destructive = true };

    private static readonly ProtoId<PlatoonPrototype> USCM = "USCM";

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: RMCCrateBase
  id: CMUTestAirdropNestedCrate
  components:
  - type: StorageFill
    contents:
    - id: RMCSecureCaseM54CMagHalf
    - id: CMWirecutter
";

    [TestCase("CMUAirdropConsoleGovfor")]
    [TestCase("CMUAirdropTabletGovfor")]
    public async Task OrdersLandInOneCrateOnTheChosenBeacon(string prototype)
    {
        EntityUid console = default, user = default, beacon = default, crate = default;
        MapId mapId = default;
        EntityCoordinates target = default;
        CMUAirdropConsoleComponent airdrop = default!;
        RequisitionsElevatorComponent hold = default!;

        void Launch() => SEntMan.EventBus.RaiseEvent(EventSource.Local, new CMUAirdropLaunchEvent(
            SEntMan.GetNetEntity(console), SEntMan.GetNetEntity(user), SEntMan.GetNetEntity(beacon)));

        await Server.WaitAssertion(() =>
        {
            var platoons = Server.System<PlatoonSpawnRuleSystem>();
            platoons.SelectedGovforPlatoon = platoons.SelectedOpforPlatoon = SProtoMan.Index(USCM);
            var maps = SEntMan.System<SharedMapSystem>();
            var planet = maps.CreateMap(out mapId, runMapInit: true);
            var grid = SEntMan.EnsureComponent<MapGridComponent>(planet);
            var floor = new Tile(Server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            for (var x = -4; x <= 14; x++)
            for (var y = -4; y <= 4; y++)
                maps.SetTile(planet, grid, new Vector2i(x, y), floor);

            var at = new EntityCoordinates(planet, .5f, .5f);
            target = new EntityCoordinates(planet, 10.5f, .5f);
            console = SEntMan.SpawnEntity(prototype, at);
            user = SEntMan.SpawnEntity("CMMobHuman", at);
            if (SEntMan.HasComponent<ItemComponent>(console))
                Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(user, console), Is.True);
            airdrop = SEntMan.GetComponent<CMUAirdropConsoleComponent>(console);
            var computer = SEntMan.GetComponent<RequisitionsComputerComponent>(console);
            var account = SEntMan.GetComponent<RequisitionsAccountComponent>(computer.Account!.Value);
            Server.System<RequisitionsSystem>().ChangeBudget(30000, "govfor");
            var funds = account.Balance;

            SEntMan.EventBus.RaiseLocalEvent(console, new BeforeActivatableUIOpenEvent(user));
            hold = SEntMan.GetComponent<RequisitionsElevatorComponent>(airdrop.Hold!.Value);

            // Ordering works without any elevator on the map.
            SEntMan.EventBus.RaiseLocalEvent(console, new RequisitionsBuyMsg(0, 0)
            {
                Actor = user,
                UiKey = RequisitionsUIKey.Key,
            });
            Assert.That(hold.Orders, Has.Count.EqualTo(1));
            Assert.That(account.Balance, Is.LessThan(funds));

            hold.Orders.Clear();
            hold.Orders.Add(new RequisitionsEntry { Crate = "CMUTestAirdropNestedCrate", Cost = 100 });
            hold.Orders.Add(new RequisitionsEntry { Crate = "CMWirecutter", Cost = 10 });
            hold.Orders.Add(new RequisitionsEntry { Crate = "RMCCrateBase", Cost = 10 });

            var balance = account.Balance;
            SEntMan.EventBus.RaiseEvent(EventSource.Local,
                new CMUAirdropPrintBeaconEvent(SEntMan.GetNetEntity(console), SEntMan.GetNetEntity(user)));
            Assert.That(account.Balance, Is.EqualTo(balance - 500));
            beacon = SEntMan.EntityQuery<CMUAirdropBeaconComponent>().Single().Owner;

            // Neither a carried beacon nor one that is switched off can be targeted.
            Assert.That(SEntMan.System<ItemToggleSystem>().TryActivate(beacon), Is.True);
            Launch();
            Assert.That(airdrop.Target, Is.Null);

            SEntMan.System<SharedHandsSystem>().TryDrop(user, beacon, checkActionBlocker: false);
            SEntMan.System<SharedTransformSystem>().SetCoordinates(beacon, target);
            SEntMan.System<ItemToggleSystem>().TryDeactivate(beacon);
            Launch();
            Assert.That(airdrop.Target, Is.Null);

            Assert.That(SEntMan.System<ItemToggleSystem>().TryActivate(beacon), Is.True);
            Launch();
            Assert.That(airdrop.Target, Is.Not.Null);
        });

        await RunSeconds(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(beacon), Is.True);
            Assert.That(airdrop.Target, Is.Null);
            Assert.That(hold.Orders, Is.Empty);

            var crates = new List<EntityUid>();
            var query = SEntMan.EntityQueryEnumerator<RequisitionsCrateComponent, MetaDataComponent>();
            while (query.MoveNext(out var uid, out _, out var meta))
            {
                Assert.That(meta.EntityPrototype?.ID, Is.Not.EqualTo("CMUTestAirdropNestedCrate"));
                if (meta.EntityPrototype?.ID == "CMUAirdropCrate")
                    crates.Add(uid);
            }

            Assert.That(crates, Has.Count.EqualTo(1));
            crate = crates[0];
            var contents = SEntMan.GetComponent<EntityStorageComponent>(crate).Contents.ContainedEntities;
            Assert.That(contents.Count(item => SEntMan.GetComponent<MetaDataComponent>(item).EntityPrototype?.ID == "CMMagazineRifleM54C"),
                Is.EqualTo(10));
            Assert.That(contents.Count(item => SEntMan.GetComponent<MetaDataComponent>(item).EntityPrototype?.ID == "CMWirecutter"),
                Is.EqualTo(2));
            Assert.That(contents.Any(item => SEntMan.HasComponent<CrateOpenableComponent>(item) ||
                                             SEntMan.HasComponent<EntityStorageComponent>(item)), Is.False);
        });

        await RunSeconds(15);
        await Server.WaitAssertion(() =>
        {
            var transform = SEntMan.System<SharedTransformSystem>();
            var landed = transform.GetMapCoordinates(crate);
            Assert.That(landed.MapId, Is.EqualTo(mapId));
            Assert.That((landed.Position - transform.ToMapCoordinates(target).Position).Length(), Is.LessThan(1f));
        });

        // The beacon works again after the cooldown, and the next crate must not crush the first one.
        await RunSeconds(15);
        await Server.WaitAssertion(() =>
        {
            hold.Orders.Add(new RequisitionsEntry { Crate = "CMWirecutter", Cost = 10 });
            Launch();
            Assert.That(airdrop.Target, Is.Not.Null);
        });

        await RunSeconds(18);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(beacon), Is.True);
            Assert.That(SEntMan.EntityExists(crate), Is.True);
            Assert.That(SEntMan.GetComponent<EntityStorageComponent>(crate).Contents.ContainedEntities, Has.Count.EqualTo(12));

            var transform = SEntMan.System<SharedTransformSystem>();
            var crates = new List<EntityUid>();
            var query = SEntMan.EntityQueryEnumerator<CMUAirdropCargoComponent, MetaDataComponent>();
            while (query.MoveNext(out var uid, out _, out var meta))
            {
                if (meta.EntityPrototype?.ID == "CMUAirdropCrate")
                    crates.Add(uid);
            }

            Assert.That(crates, Has.Count.EqualTo(2));
            var second = crates.Single(uid => uid != crate);
            var distance = (transform.GetMapCoordinates(second).Position - transform.GetMapCoordinates(crate).Position).Length();
            Assert.That(transform.GetMapCoordinates(second).MapId, Is.EqualTo(mapId));
            Assert.That(distance, Is.InRange(0.9f, 4.3f));
        });
    }
}
