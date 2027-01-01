#pragma warning disable RA0002 // The cycle, acid and fire timers are checked through restricted fields.

using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.Decals;
using Content.Server.Fluids.EntitySystems;
using Content.Shared._RMC14.Atmos;
using Content.Shared._RMC14.Dropship;
using Content.Shared._RMC14.Xenonids.Acid;
using Content.Shared.CMU14.Weather;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Weather;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.CMU14.Weather;

[TestFixture]
public sealed class CMUWeatherCycleTest : CMUWeatherTestBase
{
    private const string Rain = "CMUWeatherStrataStormLight";
    private static readonly EntProtoId Acid = "XenoAcidNormal";
    private static readonly EntProtoId TileFire = "RMCTileFire";

    [Test]
    public async Task CycleWarnsRunsThenCoolsDown()
    {
        await Server.WaitAssertion(() =>
        {
            var weather = Server.System<SharedWeatherSystem>();
            var cycle = AddCycle(new CMUWeatherEvent { WeatherType = Rain, Duration = TimeSpan.FromSeconds(3) });
            cycle.WarnTime = TimeSpan.FromSeconds(2);
            cycle.MinTimeBetweenEvents = TimeSpan.FromSeconds(4);

            cycle.CyclePaused = true;
            Tick();
            Assert.That(cycle.State, Is.EqualTo(CMUWeatherCycleState.Idle), "A paused cycle must not roll.");

            cycle.CyclePaused = false;
            Tick();
            Assert.That(cycle.State, Is.EqualTo(CMUWeatherCycleState.Warning));
            Assert.That(weather.HasWeather(_map.MapId, Rain), Is.False, "The warning must come before the weather.");

            Tick(2);
            Assert.That(cycle.State, Is.EqualTo(CMUWeatherCycleState.Running));
            Assert.That(weather.HasWeather(_map.MapId, Rain), Is.True);

            Tick(3);
            Assert.That(cycle.State, Is.EqualTo(CMUWeatherCycleState.Cooldown));
            Assert.That(cycle.CheckCooldown, Is.EqualTo(TimeSpan.FromSeconds(4)));

            Tick(4);
            Assert.That(cycle.State, Is.EqualTo(CMUWeatherCycleState.Idle));
        });
    }

    [Test]
    public async Task RainDilutesEachAcidOncePerStorm()
    {
        await Server.WaitAssertion(() =>
        {
            var acid = Server.System<SharedXenoAcidSystem>();
            var target = SEntMan.SpawnEntity(null, _map.GridCoords);
            StartStorm(smothering: 5);

            acid.ApplyAcid(Acid, XenoAcidStrength.Normal, target, 10, 4, TimeSpan.FromSeconds(100));
            Tick();
            AssertHalved("Strength 5 must halve the acid.");
            Tick(3);
            AssertHalved("The same acid must only be diluted once per storm.");

            acid.RemoveAcid(target);
            acid.ApplyAcid(Acid, XenoAcidStrength.Normal, target, 10, 4, TimeSpan.FromSeconds(100));
            Tick();
            AssertHalved("New acid on the same target must be diluted too.");

            void AssertHalved(string message)
            {
                var corroding = SEntMan.GetComponent<TimedCorrodingComponent>(target);
                Assert.That(corroding.Dps, Is.EqualTo(5).Within(0.001), message);
                Assert.That(corroding.LightDps, Is.EqualTo(2).Within(0.001), message);
                Assert.That((corroding.CorrodesAt - Server.Timing.CurTime).TotalSeconds, Is.EqualTo(50).Within(0.001), message);
            }
        });
    }

    [Test]
    public async Task RainSmothersOnlyExposedTileFires()
    {
        await Server.WaitAssertion(() =>
        {
            var maps = Server.System<SharedMapSystem>();
            var tiles = Server.ResolveDependency<ITileDefinitionManager>();
            var shelteredTile = _map.Tile.GridIndices + new Vector2i(3, 0);
            // Plating is not open to weather.
            maps.SetTile(_map.Grid, shelteredTile, new Tile(tiles["Plating"].TileId));

            var exposed = SEntMan.SpawnEntity(TileFire, _map.GridCoords);
            var sheltered = SEntMan.SpawnEntity(TileFire, maps.GridTileToLocal(_map.Grid, _map.Grid.Comp, shelteredTile));
            var exposedFire = SEntMan.GetComponent<TileFireComponent>(exposed);
            var shelteredFire = SEntMan.GetComponent<TileFireComponent>(sheltered);
            exposedFire.Duration = shelteredFire.Duration = TimeSpan.FromSeconds(10);
            StartStorm(smothering: 4);

            Tick();
            Assert.That(exposedFire.Duration, Is.EqualTo(TimeSpan.FromSeconds(6)));
            Tick(2);
            Assert.That(SEntMan.IsQueuedForDeletion(exposed), Is.True, "Rain must put the fire out once its time is gone.");
            Assert.That(SEntMan.IsQueuedForDeletion(sheltered), Is.False);
            Assert.That(shelteredFire.Duration, Is.EqualTo(TimeSpan.FromSeconds(10)), "Rain must not reach a sheltered fire.");
        });
    }

    /// <summary>
    ///     Drag marks are decals. Rain washes them once the first dropship has landed, but not under a roof.
    /// </summary>
    [Test]
    public async Task RainWashesExposedBloodTrailsAfterTheFirstDrop()
    {
        await Server.WaitAssertion(() =>
        {
            var decals = Server.System<DecalSystem>();
            var maps = Server.System<SharedMapSystem>();
            var tiles = Server.ResolveDependency<ITileDefinitionManager>();
            var shelteredTile = _map.Tile.GridIndices + new Vector2i(1, 0);
            // Plating is not open to weather. It must touch the first tile, or the grid splits.
            maps.SetTile(_map.Grid, shelteredTile, new Tile(tiles["Plating"].TileId));
            var shelteredCoords = maps.GridTileToLocal(_map.Grid, _map.Grid.Comp, shelteredTile);

            Assert.That(decals.TryAddDecal("FootprintDragging1", _map.GridCoords, out var exposed, cleanable: true), Is.True);
            Assert.That(decals.TryAddDecal("FootprintDragging1", shelteredCoords, out var sheltered, cleanable: true), Is.True);
            StartStorm(smothering: 0, minutes: 60);

            // Each 5 second sweep has a 5% chance, so 1500 seconds leaves it with odds of about 1 in 5 million.
            Tick(1500);
            Assert.That(decals.ContainsDecal(_map.Grid, exposed), Is.True, "Blood must stay before the first drop.");

            LandDropship();
            Tick(1500);
            Assert.That(decals.ContainsDecal(_map.Grid, exposed), Is.False, "Rain must wash the trail away.");
            Assert.That(decals.ContainsDecal(_map.Grid, sheltered), Is.True, "Rain must not reach a sheltered trail.");
        });
    }

    /// <summary>
    ///     Puddles follow the same rules as drag marks: first drop, roofs and tents.
    /// </summary>
    [Test]
    public async Task RainWashesExposedPuddlesAfterTheFirstDrop()
    {
        EntityUid exposed = default, roofed = default, tented = default;
        await Server.WaitAssertion(() =>
        {
            var maps = Server.System<SharedMapSystem>();
            var tiles = Server.ResolveDependency<ITileDefinitionManager>();
            var origin = _map.Tile.GridIndices;
            for (var x = 1; x <= 6; x++)
            {
                maps.SetTile(_map.Grid, origin + new Vector2i(x, 0), new Tile(tiles["FloorBasalt"].TileId));
            }

            // Plating is not open to weather.
            maps.SetTile(_map.Grid, origin + new Vector2i(-1, 0), new Tile(tiles["Plating"].TileId));
            SEntMan.SpawnEntity("RMCTentUNMCBig", Coords(5));

            exposed = Spill(0);
            roofed = Spill(-1);
            tented = Spill(5);
            StartStorm(smothering: 0, minutes: 60);

            EntityCoordinates Coords(int x) => maps.GridTileToLocal(_map.Grid, _map.Grid.Comp, origin + new Vector2i(x, 0));

            EntityUid Spill(int x)
            {
                Assert.That(Server.System<PuddleSystem>().TrySpillAt(Coords(x), new Solution("Blood", 15), out var puddle), Is.True);
                return puddle;
            }
        });

        // Rain washes puddles every 10 seconds.
        await RunSeconds(25);
        var before = 0f;
        await Server.WaitPost(() =>
        {
            before = Volume(exposed);
            LandDropship();
        });
        await RunSeconds(25);

        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            Assert.That(before, Is.EqualTo(15f), "Puddles must stay before the first drop.");
            Assert.That(Volume(exposed), Is.LessThan(15f), "Rain must wash the puddle away.");
            Assert.That(Volume(roofed), Is.EqualTo(15f), "Rain must not reach a puddle under a roof.");
            Assert.That(Volume(tented), Is.EqualTo(15f), "Rain must not reach a puddle under a tent.");
        }));

        float Volume(EntityUid puddle)
        {
            return Server.System<SharedSolutionContainerSystem>().TryGetSolution(puddle, "puddle", out _, out var solution)
                ? solution.Volume.Float()
                : 0f;
        }
    }

    /// <summary>
    ///     Puddle washing and Yautja cloaks tell rain apart by CMURainWash, and nothing else fails when it is forgotten.
    /// </summary>
    [Test]
    public async Task EveryRainIsMarkedAsRain()
    {
        await Server.WaitAssertion(() =>
        {
            var factory = SEntMan.ComponentFactory;
            // Rain is told apart by its sprite: rain, or the Strata storms, which are all rain.
            var rain = SProtoMan.EnumeratePrototypes<EntityPrototype>()
                .Where(proto => !proto.Abstract &&
                                proto.TryComp<WeatherStatusEffectComponent>(out var weather, factory) &&
                                weather.Sprite is SpriteSpecifier.Rsi rsi &&
                                (rsi.RsiState.Contains("rain") || rsi.RsiState.StartsWith("strata_storm")))
                .ToList();

            Assert.That(rain, Is.Not.Empty);
            Assert.Multiple(() =>
            {
                foreach (var proto in rain)
                {
                    Assert.That(proto.HasComp<CMURainWashComponent>(factory), Is.True, $"{proto.ID} needs CMURainWash.");
                }
            });
        });
    }

    [Test]
    public async Task RainReachesOnlyExposedEntities()
    {
        await Server.WaitAssertion(() =>
        {
            var maps = Server.System<SharedMapSystem>();
            var weather = Server.System<CMUWeatherSystem>();
            var tiles = Server.ResolveDependency<ITileDefinitionManager>();
            var tile = _map.Tile.GridIndices + new Vector2i(1, 0);
            maps.SetTile(_map.Grid, tile, new Tile(tiles["Plating"].TileId));
            var outside = SEntMan.SpawnEntity(null, _map.GridCoords);
            var inside = SEntMan.SpawnEntity(null, maps.GridTileToLocal(_map.Grid, _map.Grid.Comp, tile));

            Assert.That(weather.IsRainedOn(outside), Is.False, "It is not raining yet.");
            weather.SetNetworkWeather(_map.MapUid, "CMUWeatherSolarisSand", null);
            Assert.That(weather.IsRainedOn(outside), Is.False, "Sand is not rain.");
            weather.SetNetworkWeather(_map.MapUid, Rain, null);
            Assert.That(weather.IsRainedOn(outside), Is.True);
            Assert.That(weather.IsRainedOn(inside), Is.False);
        });
    }

    [Test]
    public async Task SirensSoundOnlyInSirenModes()
    {
        await Server.WaitAssertion(() =>
        {
            var weather = Server.System<CMUWeatherSystem>();
            var cycle = AddCycle(new CMUWeatherEvent { WeatherType = Rain, WarningMode = CMUWeatherWarningMode.SirenOnly });
            Assert.That(weather.TestSirens((_map.MapUid, cycle)), Is.Zero);
            SEntMan.SpawnEntity("CMUMachineryWeatherSiren", _map.GridCoords);
            Assert.That(weather.TestSirens((_map.MapUid, cycle)), Is.EqualTo(1));

            // Every warning mode must get through its warning.
            foreach (var mode in Enum.GetValues<CMUWeatherWarningMode>())
            {
                cycle.WeatherEvents[0].WarningMode = mode;
                Assert.That(weather.TryStartWeatherEvent((_map.MapUid, cycle), 0, false, out var message), Is.True, message);
                Assert.That(cycle.State, Is.EqualTo(CMUWeatherCycleState.Warning));
                Assert.That(weather.TryEndWeather((_map.MapUid, cycle), out _), Is.True);
            }
        });
    }

    [Test]
    public async Task RollNowNeedsACycleThatCanRoll()
    {
        await Server.WaitAssertion(() =>
        {
            var weather = Server.System<CMUWeatherSystem>();
            var cycle = AddCycle(new CMUWeatherEvent { WeatherType = Rain, Duration = TimeSpan.FromMinutes(5) });
            cycle.CheckCooldown = TimeSpan.FromMinutes(5);

            weather.SetPaused((_map.MapUid, cycle), true);
            Assert.That(weather.TryRollNow((_map.MapUid, cycle), out _), Is.False, "A paused cycle never rolls.");
            weather.SetPaused((_map.MapUid, cycle), false);
            Assert.That(weather.TryRollNow((_map.MapUid, cycle), out _), Is.True);
            Tick();
            Assert.That(cycle.State, Is.EqualTo(CMUWeatherCycleState.Warning));
            Assert.That(weather.TryRollNow((_map.MapUid, cycle), out _), Is.False, "Weather is already on its way.");
        });
    }

    private void StartStorm(int smothering, int minutes = 5)
    {
        Start(new CMUWeatherEvent
        {
            WeatherType = Rain,
            Duration = TimeSpan.FromMinutes(minutes),
            FireSmotheringStrength = smothering,
        });
    }

    private void LandDropship()
    {
        var ship = SEntMan.SpawnEntity(null, _map.GridCoords);
        var landed = new DropshipLandedOnPlanetEvent((ship, SEntMan.AddComponent<DropshipComponent>(ship)));
        SEntMan.EventBus.RaiseEvent(EventSource.Local, ref landed);
    }
}

#pragma warning restore RA0002
