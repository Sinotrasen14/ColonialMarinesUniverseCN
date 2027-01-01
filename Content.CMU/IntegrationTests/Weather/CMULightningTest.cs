#pragma warning disable RA0002 // Strikes are checked through restricted fields.

using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.CMU14.Weather;
using Content.Server.CMU14.ZLevels.Core;
using Content.Shared.Atmos.Components;
using Content.Shared.CMU14.SynthRepairer;
using Content.Shared.CMU14.Threats.Mobs.SubvertedSynth;
using Content.Shared.CMU14.Weapons.Taser;
using Content.Shared.CMU14.Weather;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared._RMC14.Medical.Defibrillator;
using Content.Shared.Gravity;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Interaction;
using Content.Shared.Jittering;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Roles;
using Content.Shared._RMC14.Atmos;
using Content.Shared._RMC14.Stamina;
using Content.Shared._RMC14.Stun;
using Content.Shared._RMC14.Synth;
using Robust.Shared.Audio.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.CMU14.Weather;

[TestFixture]
public sealed class CMULightningTest : CMUWeatherTestBase
{
    private const string Rain = "CMUWeatherStrataStorm";

    [Test]
    public async Task LightningFloorsAndBurnsTheLiving()
    {
        EntityUid mob = default, strike = default;
        await Server.WaitPost(() =>
        {
            mob = SEntMan.SpawnEntity("CMMobHuman", _map.GridCoords);
            strike = SpawnStrike();
        });
        await RunSeconds(1.7f);
        await Server.WaitAssertion(() => Assert.That(Damage(mob), Is.Zero, "The sparks must come first."));
        await RunSeconds(1);
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            Assert.That(SEntMan.EntityExists(strike), Is.False);
            Assert.That(Damage(mob), Is.GreaterThan(0));
            Assert.That(SEntMan.GetComponent<RMCStaminaComponent>(mob).Level, Is.EqualTo(4), "Full stamina crit.");
            Assert.That(SEntMan.HasComponent<RMCUnconsciousComponent>(mob), Is.True);
            Assert.That(SEntMan.GetComponent<FlammableComponent>(mob).OnFire, Is.True);
            Assert.That(SEntMan.Count<TileFireComponent>(), Is.Zero, "Lightning leaves no ground fire.");
            Assert.That(SEntMan.HasComponent<CMUTaserShockedComponent>(mob), Is.True, "Shocked like by a taser.");
            Assert.That(SEntMan.HasComponent<JitteringComponent>(mob), Is.True);
        }));
        await RunSeconds(4);
        await Server.WaitAssertion(() => Assert.That(SEntMan.HasComponent<CMUTaserShockedComponent>(mob), Is.False));
    }

    /// <summary>The burn after a strike may not add up to more than the strike itself.</summary>
    [Test]
    public async Task LightningBurnsBriefly([Values("CMMobHuman", "CMXenoDrone")] string proto)
    {
        EntityUid mob = default;
        await Server.WaitPost(() =>
        {
            mob = SEntMan.SpawnEntity(proto, _map.GridCoords);
            SpawnStrike();
        });
        await RunSeconds(20);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<FlammableComponent>(mob).OnFire, Is.False);
            Assert.That(Damage(mob), Is.InRange(50f, 65f));
        });
    }

    /// <summary>Admins can place a strike anywhere from the entity menu.</summary>
    [Test]
    public async Task LightningPlacedIndoorsStillHits()
    {
        EntityUid mob = default;
        await Server.WaitPost(() =>
        {
            Assert.That(SProtoMan.Index<EntityPrototype>("CMUWeatherLightningStrike").HideSpawnMenu, Is.False);
            var floor = Server.ResolveDependency<ITileDefinitionManager>()["FloorSteel"];
            Server.System<SharedMapSystem>().SetTile(_map.Grid, _map.Tile.GridIndices, new Tile(floor.TileId));
            mob = SEntMan.SpawnEntity("CMMobHuman", _map.GridCoords);
            Assert.That(Server.System<CMUWeatherSystem>().IsWeatherExposed(mob), Is.False);
            SpawnStrike();
        });
        await RunSeconds(2.5f);
        await Server.WaitAssertion(() => Assert.That(Damage(mob), Is.GreaterThan(0)));
    }

    /// <summary>A strike under a roof hits everyone in the open there, but nobody shut inside something.</summary>
    [Test]
    public async Task LightningPlacedIndoorsSparesWhoeverIsInALocker()
    {
        EntityUid mob = default;
        await Server.WaitAssertion(() =>
        {
            var floor = Server.ResolveDependency<ITileDefinitionManager>()["FloorSteel"];
            Server.System<SharedMapSystem>().SetTile(_map.Grid, _map.Tile.GridIndices, new Tile(floor.TileId));
            mob = SEntMan.SpawnEntity("CMMobHuman", _map.GridCoords);
            var locker = SEntMan.SpawnEntity(null, _map.GridCoords);
            var containers = Server.System<SharedContainerSystem>();
            Assert.That(containers.Insert(mob, containers.EnsureContainer<Container>(locker, "test")), Is.True);
            SpawnStrike();
        });
        await RunSeconds(2.5f);
        await Server.WaitAssertion(() => Assert.That(Damage(mob), Is.Zero));
    }

    [Test]
    public async Task LightningRevivesAndHurtsTheDead()
    {
        EntityUid human = default, broken = default, synth = default, armored = default, frail = default;
        await Server.WaitPost(() =>
        {
            human = SEntMan.SpawnEntity("CMMobHuman", _map.GridCoords);
            broken = SEntMan.SpawnEntity("CMMobHuman", _map.GridCoords);
            synth = SEntMan.SpawnEntity("CMMobHuman", _map.GridCoords);
            SEntMan.EnsureComponent<SynthComponent>(synth);
            Server.System<DamageableSystem>().TryChangeDamage(broken, new DamageSpecifier { DamageDict = { ["Blunt"] = 350 } }, true);
            armored = SEntMan.SpawnEntity("CMMobHuman", _map.GridCoords);
            var armor = SEntMan.SpawnEntity("CMArmorM3Medium", _map.GridCoords);
            Assert.That(SEntMan.HasComponent<RMCDefibrillatorBlockedComponent>(armor), Is.True);
            Assert.That(Server.System<InventorySystem>().TryEquip(armored, armor, "outerClothing", force: true), Is.True);
            frail = SEntMan.SpawnEntity("CMMobHuman", _map.GridCoords);
            // Heat, because blunt damage can hurt the heart too much for a defibrillator.
            Server.System<DamageableSystem>().TryChangeDamage(frail, new DamageSpecifier { DamageDict = { ["Heat"] = 270 } }, true);
            foreach (var mob in new[] { human, broken, synth, armored, frail })
                Server.System<MobStateSystem>().ChangeMobState(mob, MobState.Dead);
            SpawnStrike();
        });
        await RunSeconds(2.5f);
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            Assert.That(State(human), Is.Not.EqualTo(MobState.Dead));
            Assert.That(State(broken), Is.EqualTo(MobState.Dead), "Too damaged for a defibrillator.");
            Assert.That(State(synth), Is.Not.EqualTo(MobState.Dead));
            Assert.That(State(armored), Is.Not.EqualTo(MobState.Dead));
            Assert.That(State(frail), Is.Not.EqualTo(MobState.Dead), "The strike may not kill who it just revived.");
            Assert.That(Damage(human), Is.GreaterThanOrEqualTo(50f));
            Assert.That(Damage(synth), Is.GreaterThan(0));
            Assert.That(Damage(armored), Is.GreaterThan(0));
            Assert.That(Damage(broken), Is.GreaterThan(350f), "Whoever stays dead is still hurt.");
            Assert.That(SEntMan.GetComponent<FlammableComponent>(broken).OnFire, Is.True);
            Assert.That(SEntMan.HasComponent<JitteringComponent>(broken), Is.True);
            Assert.That(SEntMan.GetComponent<FlammableComponent>(human).OnFire, Is.True);
            Assert.That(SEntMan.HasComponent<CMUTaserShockedComponent>(human), Is.True);
        }));

        await RunSeconds(6);
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            Assert.That(SEntMan.GetComponent<FlammableComponent>(frail).OnFire, Is.False);
            Assert.That(State(frail), Is.Not.EqualTo(MobState.Dead), $"The fire killed them at {Damage(frail)}.");
            Assert.That(State(synth), Is.Not.EqualTo(MobState.Dead), $"The fire killed them at {Damage(synth)}.");
        }));

        MobState State(EntityUid uid) => SEntMan.GetComponent<MobStateComponent>(uid).CurrentState;
    }

    [Test]
    public async Task LightningThrowsHeldItemsATileAway()
    {
        EntityUid mob = default, item = default;
        await Server.WaitAssertion(() =>
        {
            for (var x = -3; x <= 3; x++)
            for (var y = -3; y <= 3; y++)
                Server.System<SharedMapSystem>().SetTile(_map.Grid, new Vector2i(x, y), _map.Tile.Tile);

            // Without gravity the item would slide on forever.
            var gravity = SEntMan.EnsureComponent<GravityComponent>(_map.Grid);
            gravity.Enabled = true;
            gravity.Inherent = true;

            mob = SEntMan.SpawnEntity("CMMobHuman", _map.GridCoords);
            item = SEntMan.SpawnEntity("Crowbar", _map.GridCoords);
            Assert.That(Server.System<SharedHandsSystem>().TryPickupAnyHand(mob, item, checkActionBlocker: false), Is.True);
            SpawnStrike();
        });
        await RunSeconds(4);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.System<SharedHandsSystem>().IsHolding(mob, item), Is.False);
            Assert.That(SEntMan.GetComponent<TransformComponent>(item).Coordinates
                .TryDistance(SEntMan, _map.GridCoords, out var distance), Is.True);
            Assert.That(distance, Is.InRange(0.6f, 1.4f));
        });
    }

    [Test]
    public async Task LightningCanTurnSyntheticsRogue([Values(0f, 1f)] float chance)
    {
        EntityUid synth = default, mind = default;
        await Server.WaitPost(() =>
        {
            synth = SEntMan.SpawnEntity("CMMobHuman", _map.GridCoords);
            SEntMan.EnsureComponent<SynthComponent>(synth);
            var minds = Server.System<SharedMindSystem>();
            mind = minds.CreateMind(null).Owner;
            minds.TransferTo(mind, synth);
            SEntMan.GetComponent<CMULightningStrikeComponent>(SpawnStrike()).RogueSynthChance = chance;
        });
        await RunSeconds(2.5f);
        await Server.WaitAssertion(() =>
        {
            var rogue = chance > 0;
            Assert.That(SEntMan.HasComponent<SubvertedSynthComponent>(synth), Is.EqualTo(rogue));
            Assert.That(Server.System<SharedRoleSystem>().MindIsAntagonist(mind), Is.EqualTo(rogue));
            Assert.That(Server.System<SharedRoleSystem>().MindGetAllRoleInfo(mind)
                .Any(role => role.Prototype == "RunawaySynthRole"), Is.EqualTo(rogue));
            if (!rogue)
                return;

            var reset = new CMULiveSynthResetEvent(synth);
            SEntMan.EventBus.RaiseLocalEvent(SEntMan.SpawnEntity("RMCSynthResetKey", _map.GridCoords), ref reset);
            Assert.That(Server.System<SharedRoleSystem>().MindIsAntagonist(mind), Is.False, "A reset key undoes it.");
        });
    }

    /// <summary>Whoever is on another floor hears the thunder but not the strike, even right below it.</summary>
    [Test]
    public async Task OtherFloorsHearOnlyThunder([Values] bool otherFloor)
    {
        var floor = await Pair.CreateTestMap(initialized: true, "FloorBasalt");
        EntityUid player = default, network = default;
        await Server.WaitAssertion(() =>
        {
            var zLevels = Server.System<CMUZLevelsSystem>();
            var zNetwork = zLevels.CreateZNetwork();
            network = zNetwork;
            Assert.That(zLevels.TryAddMapsIntoZNetwork(zNetwork, new Dictionary<EntityUid, int>
            {
                [_map.MapUid] = 0,
                [floor.MapUid] = 1,
            }), Is.True);
            player = SEntMan.SpawnEntity("CMMobHuman", otherFloor ? floor.GridCoords : _map.GridCoords);
            Server.PlayerMan.SetAttachedEntity(Server.PlayerMan.Sessions.Single(), player);
            SpawnStrike();
        });

        // The sounds are short, so look for them on the way.
        HashSet<EntityUid> strikes = [], thunder = [];
        for (var i = 0; i < 30; i++)
        {
            await RunSeconds(0.1f);
            await Server.WaitPost(() =>
            {
                var sounds = SEntMan.EntityQueryEnumerator<AudioComponent, TransformComponent>();
                while (sounds.MoveNext(out var uid, out var audio, out var xform))
                {
                    if (xform.MapUid != SEntMan.GetComponent<TransformComponent>(player).MapUid || audio.IncludedEntities?.Contains(player) != true)
                        continue;

                    if (audio.FileName.EndsWith("lightning_strike.ogg"))
                        strikes.Add(uid);
                    else if (audio.FileName.Contains("thunderclap"))
                        thunder.Add(uid);
                }
            });
        }

        Assert.That(strikes, Has.Count.EqualTo(otherFloor ? 0 : 1));
        Assert.That(thunder, Has.Count.EqualTo(otherFloor ? 1 : 0));

        // Only the last test map is cleaned up by itself.
        await Server.WaitPost(() =>
        {
            SEntMan.DeleteEntity(network);
            SEntMan.DeleteEntity(_map.MapUid);
        });
    }

    [Test]
    public async Task StormsStrikeOnlyOpenGround([Values] bool playerOutside)
    {
        EntityCoordinates open = default;
        await Server.WaitAssertion(() =>
        {
            // Like a planet, the map itself is the ground. A landed ship, closed to weather, covers all but the last tile.
            var maps = Server.System<SharedMapSystem>();
            var ground = new Entity<MapGridComponent>(_map.MapUid, SEntMan.EnsureComponent<MapGridComponent>(_map.MapUid));
            var ship = _map.Grid;
            var plating = new Tile(Server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            for (var x = 0; x < 10; x++)
            {
                maps.SetTile(ground, new Vector2i(x, 0), _map.Tile.Tile);
                if (x < 9)
                    maps.SetTile(ship, new Vector2i(x, 0), plating);
            }

            open = maps.GridTileToLocal(ground, ground.Comp, new Vector2i(9, 0));

            if (playerOutside)
            {
                var player = SEntMan.SpawnEntity("CMMobHuman", open);
                Server.PlayerMan.SetAttachedEntity(Server.PlayerMan.Sessions.Single(), player);
            }

            Start(new CMUWeatherEvent { WeatherType = Rain, Duration = TimeSpan.FromMinutes(10), StrikeChance = 1 });
        });

        var strikes = 0;
        for (var i = 0; i < 15; i++)
        {
            await RunSeconds(1);
            await Server.WaitAssertion(() =>
            {
                var query = SEntMan.EntityQueryEnumerator<CMULightningStrikeComponent, TransformComponent>();
                while (query.MoveNext(out _, out var xform))
                {
                    strikes++;
                    Assert.That(xform.Coordinates, Is.EqualTo(open));
                }
            });
        }

        Assert.That(strikes, Is.GreaterThan(0));
        await RunSeconds(2);
    }

    private EntityUid SpawnStrike() => SEntMan.SpawnEntity("CMUWeatherLightningStrike", _map.GridCoords);
}

#pragma warning restore RA0002
