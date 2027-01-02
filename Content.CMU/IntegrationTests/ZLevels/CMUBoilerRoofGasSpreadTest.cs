#pragma warning disable RA0002 // Set LookUp on the test boiler for cross-z bombard.
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server.Atmos.EntitySystems;
using Content.Server.CMU14.ZLevels.Core;
using Content.Server.Spreader;
using Content.Shared._RMC14.Actions;
using Content.Shared._RMC14.Smoke;
using Content.Shared._RMC14.Xenonids.Bombard;
using Content.Shared._RMC14.Xenonids.Plasma;
using Content.Shared.Atmos;
using Content.Shared.CMU14.ZLevels.Core.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.IntegrationTests.CMU14.ZLevels;

/// <summary>
/// Regression tests for BUG-1565: boiler bombard gas (and other spreaders on planet maps) must disperse
/// across walkable roof and grate tiles that carry <c>isSpace: true</c> for ambient atmosphere inheritance.
/// </summary>
[TestFixture]
[TestOf(typeof(SpreaderSystem))]
public sealed class CMUBoilerRoofGasSpreadTest : GameTest
{
    [TestPrototypes]
    private const string Prototypes = """
        - type: edgeSpreader
          id: CMUTestRoofNonOpenAirSpreader
          updatesPerSecond: 1

        - type: entity
          id: CMUTestRoofNonOpenAirSpreaderEntity
          components:
          - type: Transform
            anchored: true
          - type: EdgeSpreader
            id: CMUTestRoofNonOpenAirSpreader
        """;

    private readonly List<EntityUid> _cleanup = new();

    [Test]
    public async Task BoilerBombardGasSpreadsOnWalkableRoofZ1ToZ1AndZ0ToZ1()
    {
        EntityUid lower = default;
        EntityUid upper = default;
        MapGridComponent lowerGrid = default!;
        MapGridComponent upperGrid = default!;
        EntityUid boilerZ1 = default;
        EntityUid boilerZ0 = default;

        await Server.WaitAssertion(() =>
        {
            var maps = Server.System<SharedMapSystem>();
            var atmos = Server.System<AtmosphereSystem>();
            var tiles = Server.ResolveDependency<ITileDefinitionManager>();
            var plating = new Tile(tiles["Plating"].TileId);
            var roof = new Tile(tiles["CMURoofDestroyable"].TileId);

            lower = maps.CreateMap(runMapInit: true);
            upper = maps.CreateMap(runMapInit: true);
            _cleanup.Add(lower);
            _cleanup.Add(upper);

            lowerGrid = SEntMan.EnsureComponent<MapGridComponent>(lower);
            upperGrid = SEntMan.EnsureComponent<MapGridComponent>(upper);

            var moles = new float[Atmospherics.AdjustedNumberOfGases];
            moles[(int) Gas.Oxygen] = 21.8f;
            moles[(int) Gas.Nitrogen] = 81.2f;
            atmos.SetMapAtmosphere(lower, false, new GasMixture(moles, Atmospherics.T20C));
            atmos.SetMapAtmosphere(upper, false, new GasMixture(moles, Atmospherics.T20C));

            for (var x = -8; x <= 14; x++)
            for (var y = -8; y <= 14; y++)
            {
                maps.SetTile(lower, lowerGrid, new Vector2i(x, y), plating);
                maps.SetTile(upper, upperGrid, new Vector2i(x, y), roof);
            }

            // Carve an opening directly above the Z0 boiler so it can lob a glob up onto the Z1 roof.
            maps.SetTile(upper, upperGrid, new Vector2i(0, 0), Tile.Empty);

            var z = Server.System<CMUZLevelsSystem>();
            var network = z.CreateZNetwork();
            _cleanup.Add(network.Owner);
            Assert.That(z.TryAddMapsIntoZNetwork(network, new() { [lower] = 0, [upper] = 1 }), Is.True);

            boilerZ1 = SEntMan.SpawnEntity("RMCXenoBoiler", maps.GridTileToLocal(upper, upperGrid, new Vector2i(0, 8)));
            boilerZ0 = SEntMan.SpawnEntity("RMCXenoBoiler", maps.GridTileToLocal(lower, lowerGrid, new Vector2i(0, 0)));
            SEntMan.EnsureComponent<CMUZLevelViewerComponent>(boilerZ0).LookUp = true;

            var plasmaZ1 = SEntMan.GetComponent<XenoPlasmaComponent>(boilerZ1);
            plasmaZ1.Plasma = plasmaZ1.MaxPlasma;
            var plasmaZ0 = SEntMan.GetComponent<XenoPlasmaComponent>(boilerZ0);
            plasmaZ0.Plasma = plasmaZ0.MaxPlasma;

            var actions = SEntMan.System<SharedRMCActionsSystem>();
            var actionZ1 = actions.GetActionsWithEvent<XenoBombardActionEvent>(boilerZ1).Single();
            var evZ1 = new XenoBombardActionEvent
            {
                Performer = boilerZ1,
                Action = actionZ1,
                Target = maps.GridTileToLocal(upper, upperGrid, new Vector2i(5, 8)),
            };
            SEntMan.EventBus.RaiseLocalEvent(boilerZ1, evZ1);
            Assert.That(evZ1.Handled, Is.True, "Z1-to-Z1 boiler bombard should start.");

            var actionZ0 = actions.GetActionsWithEvent<XenoBombardActionEvent>(boilerZ0).Single();
            var evZ0 = new XenoBombardActionEvent
            {
                Performer = boilerZ0,
                Action = actionZ0,
                Target = maps.GridTileToLocal(lower, lowerGrid, new Vector2i(5, 0)),
            };
            SEntMan.EventBus.RaiseLocalEvent(boilerZ0, evZ0);
            Assert.That(evZ0.Handled, Is.True, "Z0-to-Z1 boiler bombard should start.");
        });

        // Wait for the 4.5s bombard do-after + projectile travel (~0.7s) to detonate on Z1.
        await Server.WaitRunTicks(360);

        await Server.WaitAssertion(() =>
        {
            var spreader = Server.System<SpreaderSystem>();
            var spreaderGrid = SEntMan.GetComponent<SpreaderGridComponent>(upper);

            // Step several spread cycles so both acid clouds expand across neighboring roof tiles.
            for (var step = 0; step < 6; step++)
            {
                spreaderGrid.UpdateAccumulator = 0;
                spreader.Update(0);
            }

            var maps = Server.System<SharedMapSystem>();
            var z1ToZ1Tiles = new HashSet<Vector2i>();
            var z0ToZ1Tiles = new HashSet<Vector2i>();

            var query = SEntMan.EntityQueryEnumerator<EvenSmokeComponent, TransformComponent>();
            while (query.MoveNext(out _, out var smoke, out var xform))
            {
                if (smoke.Spawn != "RMCSmokeAcid" || xform.MapUid != upper)
                    continue;

                var tile = maps.TileIndicesFor(upper, upperGrid, xform.Coordinates);
                if (tile.Y >= 4)
                    z1ToZ1Tiles.Add(tile);
                else
                    z0ToZ1Tiles.Add(tile);
            }

            Assert.Multiple(() =>
            {
                Assert.That(z1ToZ1Tiles.Count, Is.GreaterThan(1),
                    "Z1-to-Z1 boiler acid gas must spread across walkable roof tiles instead of staying on 1 tile.");
                Assert.That(z0ToZ1Tiles.Count, Is.GreaterThan(1),
                    "Z0-to-Z1 boiler acid gas must spread across walkable roof tiles instead of staying on 1 tile.");
            });
        });
    }

    [Test]
    public async Task NonOpenAirSpreaderSpreadsOnPlanetRoofAndGrateButNotOpenAirOrVacuumSpace()
    {
        await Server.WaitAssertion(() =>
        {
            var maps = Server.System<SharedMapSystem>();
            var atmos = Server.System<AtmosphereSystem>();
            var tiles = Server.ResolveDependency<ITileDefinitionManager>();
            var roof = new Tile(tiles["CMURoofDestroyable"].TileId);
            var grate = new Tile(tiles["AU14LatticeTile2"].TileId);
            var plating = new Tile(tiles["Plating"].TileId);

            // 1. Planet map (MapAtmosphere.Space = false): solid isSpace roof/grate tiles are walkable outdoor floors.
            var planetMap = maps.CreateMap(runMapInit: true);
            _cleanup.Add(planetMap);
            var planetGrid = SEntMan.EnsureComponent<MapGridComponent>(planetMap);
            var moles = new float[Atmospherics.AdjustedNumberOfGases];
            moles[(int) Gas.Oxygen] = 21.8f;
            moles[(int) Gas.Nitrogen] = 81.2f;
            atmos.SetMapAtmosphere(planetMap, false, new GasMixture(moles, Atmospherics.T20C));

            var origin = new Vector2i(0, 0);
            var roofNorth = new Vector2i(0, 1);
            var grateEast = new Vector2i(1, 0);
            var platingSouth = new Vector2i(0, -1);
            var emptyWest = new Vector2i(-1, 0);

            maps.SetTile(planetMap, planetGrid, origin, roof);
            maps.SetTile(planetMap, planetGrid, roofNorth, roof);
            maps.SetTile(planetMap, planetGrid, grateEast, grate);
            maps.SetTile(planetMap, planetGrid, platingSouth, plating);
            maps.SetTile(planetMap, planetGrid, emptyWest, Tile.Empty);

            var spreader = Server.System<SpreaderSystem>();
            var planetSpreader = SEntMan.SpawnEntity("CMUTestRoofNonOpenAirSpreaderEntity",
                maps.GridTileToLocal(planetMap, planetGrid, origin));
            spreader.GetNeighbors(planetSpreader, SComp<TransformComponent>(planetSpreader),
                "CMUTestRoofNonOpenAirSpreader", out var planetFree, out _, out _);

            var planetIndices = new HashSet<Vector2i>();
            foreach (var (_, tileRef) in planetFree)
                planetIndices.Add(tileRef.GridIndices);

            // 2. Vacuum space map (MapAtmosphere.Space = true): isSpace roof/grate tiles remain blocked by space.
            var spaceMap = maps.CreateMap(runMapInit: true);
            _cleanup.Add(spaceMap);
            var spaceGrid = SEntMan.EnsureComponent<MapGridComponent>(spaceMap);
            atmos.SetMapAtmosphere(spaceMap, true, GasMixture.SpaceGas);

            maps.SetTile(spaceMap, spaceGrid, origin, plating);
            maps.SetTile(spaceMap, spaceGrid, roofNorth, roof);
            maps.SetTile(spaceMap, spaceGrid, grateEast, grate);
            maps.SetTile(spaceMap, spaceGrid, platingSouth, plating);
            maps.SetTile(spaceMap, spaceGrid, emptyWest, Tile.Empty);

            var spaceSpreader = SEntMan.SpawnEntity("CMUTestRoofNonOpenAirSpreaderEntity",
                maps.GridTileToLocal(spaceMap, spaceGrid, origin));
            spreader.GetNeighbors(spaceSpreader, SComp<TransformComponent>(spaceSpreader),
                "CMUTestRoofNonOpenAirSpreader", out var spaceFree, out _, out _);

            var spaceIndices = new HashSet<Vector2i>();
            foreach (var (_, tileRef) in spaceFree)
                spaceIndices.Add(tileRef.GridIndices);

            Assert.Multiple(() =>
            {
                Assert.That(planetIndices, Is.EquivalentTo(new[] { roofNorth, grateEast, platingSouth }),
                    "On a planet map, non-open-air spreaders must spread onto walkable roof and grate tiles, but not empty air.");
                Assert.That(spaceIndices, Is.EquivalentTo(new[] { platingSouth }),
                    "On a vacuum space map, preventSpreadOnSpaced must still block isSpace tiles.");
            });
        });
    }

    [TearDown]
    public async Task CleanupScenario()
    {
        for (var i = _cleanup.Count - 1; i >= 0; i--)
            await Pair.DeleteEntityTreeLeafFirst(_cleanup[i]);
        _cleanup.Clear();
    }
}
