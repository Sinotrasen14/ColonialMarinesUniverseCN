using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared._RMC14.Requisitions;
using Content.Shared._RMC14.Requisitions.Components;
using Content.Shared._RMC14.SupplyDrop;
using Content.Shared.CMU14.Requisitions.Airdrop;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Item.ItemToggle;
using Content.Shared.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.CMU14.Requisitions;

public sealed class CMUAirdropCompleteTest : GameTest
{
    // Makes its own map and spends the shared account.
    public override PoolSettings PoolSettings => new() { Connected = true, Destructive = true };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: BaseItem
  id: CMUTestAirdropFragile
  components:
  - type: Damageable
  - type: Injurable
    damageContainer: Inorganic
  - type: Destructible
    thresholds:
    - trigger:
        !type:DamageTrigger
        damage: 1
      behaviors:
      - !type:DoActsBehavior
        acts: [ Destruction ]

- type: entity
  parent: BaseItem
  id: CMUTestAirdropBox
  components:
  - type: ContainerContainer
    containers:
      box: !type:Container
  - type: ContainerFill
    containers:
      box:
      - CMUTestAirdropFragile
      - CMUTestAirdropFragile

- type: entity
  parent: RMCCrateBase
  id: CMUTestAirdropBoxCrate
  components:
  - type: StorageFill
    contents:
    - id: CMUTestAirdropBox
";

    /// <summary>
    ///     The landing crush must spare what is boxed up inside the crate, and a machine crate must not be
    ///     swapped for the planks it is made of.
    /// </summary>
    [Test]
    public async Task BoxedItemsAndMachineCratesArriveComplete()
    {
        RequisitionsElevatorComponent hold = default!;

        int Count(string prototype)
        {
            var count = 0;
            var query = SEntMan.AllEntityQueryEnumerator<MetaDataComponent>();
            while (query.MoveNext(out _, out var meta))
            {
                if (meta.EntityPrototype?.ID == prototype)
                    count++;
            }

            return count;
        }

        EntityUid bystander = default;
        await Server.WaitAssertion(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            var planet = maps.CreateMap(out _, runMapInit: true);
            var grid = SEntMan.EnsureComponent<MapGridComponent>(planet);
            var floor = new Tile(Server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            for (var x = -4; x <= 14; x++)
            for (var y = -4; y <= 4; y++)
                maps.SetTile(planet, grid, new Vector2i(x, y), floor);

            var at = new EntityCoordinates(planet, .5f, .5f);
            var target = new EntityCoordinates(planet, 10.5f, .5f);
            var tablet = SEntMan.SpawnEntity("CMUAirdropTabletGovfor", at);
            var user = SEntMan.SpawnEntity("CMMobHuman", at);
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(user, tablet), Is.True);
            SEntMan.EventBus.RaiseLocalEvent(tablet, new BeforeActivatableUIOpenEvent(user));
            var airdrop = SEntMan.GetComponent<CMUAirdropConsoleComponent>(tablet);
            hold = SEntMan.GetComponent<RequisitionsElevatorComponent>(airdrop.Hold!.Value);
            hold.Orders.Clear();
            hold.Orders.Add(new RequisitionsEntry { Crate = "CMUTestAirdropBoxCrate", Cost = 10 });
            hold.Orders.Add(new RequisitionsEntry { Crate = "RMCCrateM2C", Cost = 10 });
            hold.Orders.Add(new RequisitionsEntry { Crate = "CMUCrateSim", Cost = 10 });

            var beacon = SEntMan.SpawnEntity("CMUAirdropBeacon", target);
            SEntMan.GetComponent<CMUAirdropBeaconComponent>(beacon).Faction = "govfor";
            Assert.That(SEntMan.System<ItemToggleSystem>().TryActivate(beacon), Is.True);

            // Lies loose under the crate, so it shows that the crush itself still works.
            bystander = SEntMan.SpawnEntity("CMUTestAirdropFragile", target);

            SEntMan.EventBus.RaiseEvent(EventSource.Local, new CMUAirdropLaunchEvent(
                SEntMan.GetNetEntity(tablet), SEntMan.GetNetEntity(user), SEntMan.GetNetEntity(beacon)));
            Assert.That(airdrop.Target, Is.Not.Null);
        });

        await RunSeconds(18);
        await Server.WaitAssertion(() =>
        {
            Assert.That(hold.Orders, Is.Empty);
            Assert.That(SEntMan.EntityExists(bystander), Is.False);
            Assert.That(Count("CMUTestAirdropFragile"), Is.EqualTo(2));
            Assert.That(Count("RMCM2CCase"), Is.EqualTo(1));
            Assert.That(Count("RMCM2CMount"), Is.EqualTo(1));
            Assert.That(Count("CMUCrateSim"), Is.EqualTo(1));
            Assert.That(SEntMan.EntityQuery<BeingSupplyDroppedComponent>().Any(), Is.False);
        });
    }
}
