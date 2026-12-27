using System.Collections.Generic;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server.CMU14.ShipWeapons;
using Content.Server.CMU14.ZLevels.Core;
using Content.Shared.CMU14.ShipWeapons;
using Content.Shared.CMU14.ZLevels.Ordnance;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.CMU14.ZLevels.Ordnance;

[TestFixture]
public sealed class CMUShipWeaponZLevelTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    [Test]
    public async Task ExplosiveStrikeHitsEveryConnectedLevelAndBreachesRoofs()
    {
        await Server.WaitAssertion(() =>
        {
            var maps = Server.System<SharedMapSystem>();
            var transform = Server.System<SharedTransformSystem>();
            var zLevels = Server.System<CMUZLevelsSystem>();
            var ordnance = Server.System<CMUTopDownOrdnanceSystem>();
            var weapons = Server.System<CMUShipWeaponsSystem>();
            var tiles = Server.ResolveDependency<ITileDefinitionManager>();
            var network = zLevels.CreateZNetwork();
            var ids = new MapId[4];
            var mapsByDepth = new Dictionary<EntityUid, int>();
            var position = new Vector2(0.5f, 0.5f);

            try
            {
                for (var depth = 0; depth < ids.Length; depth++)
                {
                    var map = maps.CreateMap(out ids[depth], runMapInit: true);
                    var grid = maps.CreateGridEntity(ids[depth]);
                    var tile = depth is 1 or 2 ? "CMURoofDestroyable" : "Plating";
                    maps.SetTile(grid, Vector2i.Zero, new Tile(tiles[tile].TileId));
                    maps.SetTile(grid, new Vector2i(5, 5), new Tile(tiles["Plating"].TileId));
                    if (depth < 3)
                        mapsByDepth.Add(map, depth);
                }

                Assert.That(zLevels.TryAddMapsIntoZNetwork(network, mapsByDepth), Is.True);
                Assert.That(weapons.StartStrike(new MapCoordinates(position, ids[0]), "CMUPrecisionStrike",
                    CMUShipWeaponBearing.North, true), Is.True);
                weapons.Update(0);

                Assert.That(ordnance.IsRoofOrLattice(new MapCoordinates(position, ids[1])), Is.False);
                Assert.That(ordnance.IsRoofOrLattice(new MapCoordinates(position, ids[2])), Is.False);

                var impactedMaps = new HashSet<MapId>();
                var query = SEntMan.EntityQueryEnumerator<MetaDataComponent, TransformComponent>();
                while (query.MoveNext(out var uid, out var metadata, out _))
                {
                    if (metadata.EntityPrototype?.ID == "RMCExplosionEffectClusterOB")
                        impactedMaps.Add(transform.GetMapCoordinates(uid).MapId);
                }

                Assert.That(impactedMaps, Is.EquivalentTo(new[] { ids[0], ids[1], ids[2] }),
                    "Every connected level receives the blast, but an unrelated map does not.");
            }
            finally
            {
                SEntMan.DeleteEntity(network);
                foreach (var id in ids)
                    maps.DeleteMap(id);
            }
        });
    }
}
