using System.Numerics;
using Content.Server.CMU14.Flora;
using Content.Shared._RMC14.Areas;
using Content.Shared._RMC14.Dropship;
using Content.Shared._RMC14.Water;
using Content.Shared.CMU14.Blackfoot;
using Content.Shared.CMU14.Dropship.MultiDeck;
using Content.Shared.CMU14.Ship.Serica;
using Content.Shared.CMU14.Traits.Phobias;
using Content.Shared.Damage;
using Content.Shared.Decals;
using Content.Shared.Ghost.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Shuttles.Components;
using Content.Shared.Tag;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server.CMU14.Ship.Serica;

public sealed partial class CMUSericaSystem
{
    [Dependency] private SharedDecalSystem _decals = default!;

    [Dependency] private SharedContainerSystem _containers = default!;
    private const string FixtureCover = "cmu-serica-covered-lights";

    [Dependency] private TagSystem _tags = default!;
    private static readonly ProtoId<TagPrototype> CatwalkTag = "Catwalk";

    // Preserve the LZ controls for the hive's return flight. Containment also
    // suspends the water sensors, speed modifiers and drowning overlays under
    // the well deck without destroying the colony's water or changing its depth.
    private void CoverLandingFixtures(Entity<CMUSericaFlightComponent> ship, Vector2i site)
    {
        var data = ship.Comp;
        var surface = Comp<MapGridComponent>(data.Surface);
        foreach (var tile in data.Footprint)
        {
            foreach (var uid in _map.GetAnchoredEntities(data.Surface, surface, site + tile))
            {
                if (TerminatingOrDeleted(uid) ||
                    !(HasComp<LandingLightComponent>(uid) || HasComp<BlackfootLandingPadLightComponent>(uid) ||
                      HasComp<DropshipTerminalComponent>(uid)))
                    continue;
                var pose = Transform(uid);
                data.CoveredFixtures[uid] = (pose.Coordinates, pose.LocalRotation, pose.Anchored);
            }
        }

        // Shepherd's Pride has both unanchored river water and a separate
        // deep-water overlay. Only inspect the surface grid, never the ship.
        var wetExits = new HashSet<Vector2i>();
        var reach = new Vector2(CMUSericaState.HalfWidth + 1, CMUSericaState.HalfHeight + 1);
        var bounds = new Box2(site - reach, site + reach);
        CollectWater<RMCWaterComponent>();
        CollectWater<CMUTraitDeepWaterComponent>();

        void CollectWater<T>() where T : Component
        {
            var waters = new HashSet<Entity<T>>();
            _lookup.GetLocalEntitiesIntersecting(data.Surface, bounds, waters,
                LookupFlags.Uncontained | LookupFlags.Approximate);
            foreach (var (uid, _) in waters)
            {
                var pose = Transform(uid);
                var offset = pose.LocalPosition.Floored() - site;
                if (pose.ParentUid != data.Surface || !data.ClearanceTiles.Contains(offset) ||
                    TerminatingOrDeleted(uid) || EntityManager.IsQueuedForDeletion(uid))
                    continue;
                data.CoveredFixtures[uid] = (pose.Coordinates, pose.LocalRotation, pose.Anchored);
                if (data.Exits.Contains(offset))
                    wetExits.Add(offset);
            }
        }

        // Shore tiles can carry water depth without any water entity. The
        // native catwalk tag covers both types at the first step off a ramp.
        foreach (var exit in data.Exits)
        {
            var tile = site + exit;
            var floor = _turf.GetContentTileDefinition(_map.GetTileRef(data.Surface, surface, tile));
            // Some mapped desert shores have no runtime water depth.
            if (!wetExits.Contains(exit) && floor.RMCWaterDepth <= 0 &&
                (floor.Parents == null || Array.IndexOf(floor.Parents, "RMCPlanetDesertWaterShoreBase") < 0))
                continue;

            var covered = false;
            foreach (var uid in _map.GetAnchoredEntities(data.Surface, surface, tile))
            {
                if (!_tags.HasTag(uid, CatwalkTag))
                    continue;
                covered = true;
                break;
            }
            if (!covered)
            {
                var position = new EntityCoordinates(data.Surface, tile + new Vector2(0.5f));
                data.RampCatwalks.Add(SpawnAttachedTo("CMCatwalk", position));
            }
        }

        // Insertion unanchors the fixtures, so finish iterating the grid first.
        if (data.CoveredFixtures.Count == 0)
            return;
        var cover = _containers.EnsureContainer<Container>(ship, FixtureCover);
        foreach (var uid in data.CoveredFixtures.Keys)
            _containers.Insert(uid, cover);
    }

    private void UncoverLandingFixtures(Entity<CMUSericaFlightComponent> ship)
    {
        var data = ship.Comp;
        foreach (var catwalk in data.RampCatwalks)
        {
            if (!TerminatingOrDeleted(catwalk))
                QueueDel(catwalk);
        }
        data.RampCatwalks.Clear();

        if (!_containers.TryGetContainer(ship, FixtureCover, out var cover))
            return;
        foreach (var (uid, pose) in data.CoveredFixtures)
        {
            if (!TerminatingOrDeleted(uid) && _containers.Remove(uid, cover,
                    destination: pose.Position, localRotation: pose.Rotation) && pose.Anchored)
                _transform.AnchorEntity(uid);
        }
        data.CoveredFixtures.Clear();
    }

    // Tree sprites extend up to 4.5 tiles from a much smaller trunk. Expand
    // the lookup only. Every actual impact must still be inside the deck mask.
    private IEnumerable<(EntityUid Entity, Vector2i Tile)> OverlappingTrees(
        EntityUid map, Box2 bounds, HashSet<Vector2i> tiles, Vector2i origin)
    {
        var trees = new HashSet<Entity<CMUTreeCanopyComponent>>();
        _lookup.GetLocalEntitiesIntersecting(map, bounds.Enlarged(5), trees,
            LookupFlags.Uncontained | LookupFlags.Approximate);
        foreach (var (uid, tree) in trees)
        {
            var pose = Transform(uid);
            if (pose.ParentUid != map || TerminatingOrDeleted(uid) || EntityManager.IsQueuedForDeletion(uid) ||
                HasComp<ActorComponent>(uid))
                continue;

            var trunk = pose.LocalPosition.Floored();
            if (tiles.Contains(trunk - origin))
            {
                yield return (uid, trunk);
                continue;
            }

            // A tree just outside the hull can still draw over the ship. Aim at
            // the closest overlapping tile, never at a structure beside the ship.
            var canopy = tree.Bounds.Translated(pose.LocalPosition);
            Vector2i? closest = null;
            var distance = float.MaxValue;
            for (var y = (int) MathF.Floor(canopy.Bottom); y < canopy.Top; y++)
            for (var x = (int) MathF.Floor(canopy.Left); x < canopy.Right; x++)
            {
                var cell = new Vector2i(x, y);
                if (!tiles.Contains(cell - origin))
                    continue;
                var d = Vector2.DistanceSquared(pose.LocalPosition, cell + new Vector2(0.5f));
                if (d >= distance)
                    continue;
                closest = cell;
                distance = d;
            }

            if (closest is { } hit)
                yield return (uid, hit);
        }
    }

    private void ClearFootprint(Entity<CMUSericaFlightComponent> ship, Vector2i site,
        Dictionary<EntityUid, EntityCoordinates> destinations)
    {
        var data = ship.Comp;
        var ground = destinations[ship.Owner].EntityId;

        // Upper projections must never enlarge the surveyed ground strike area.
        foreach (var mob in _lookup.GetEntitiesInRange<MobStateComponent>(destinations[ship.Owner], 48))
        {
            if (Transform(mob).GridUid != data.Surface)
                continue;
            var delta = _transform.GetWorldPosition(mob).Floored() - site;
            if (data.Footprint.Contains(delta))
                Crush(mob);
            else if (UnderHull(delta, 6) && !_buckle.IsBuckled(mob))
                _stun.TryKnockdown(mob.Owner, TimeSpan.FromSeconds(2));
        }

        // Each upper level needs the ship's interior plus the actual occupied
        // tiles of rotated craft, including their follower decks.
        var footprints = new Dictionary<EntityUid, HashSet<Vector2i>>();
        foreach (var (deck, destination) in destinations)
        {
            var rotation = HasComp<CMUSericaDeckComponent>(deck) ? Angle.Zero : Transform(deck).LocalRotation;
            AddDeck(deck, destination.EntityId, destination.Position, rotation);
            if (!TryComp<MultiDeckDropshipComponent>(deck, out var assembly))
                continue;
            foreach (var (offset, follower) in assembly.Decks)
            {
                if (_levels.TryMapOffset(destination.EntityId, offset, out var level))
                    AddDeck(follower, level.Value.Owner, destination.Position, rotation);
            }
        }

        foreach (var (map, tiles) in footprints)
        {
            if (tiles.Count == 0)
                continue;

            var min = new Vector2(float.MaxValue);
            var max = new Vector2(float.MinValue);
            foreach (var tile in tiles)
            {
                min = Vector2.Min(min, tile);
                max = Vector2.Max(max, tile);
            }
            var bounds = new Box2(min - Vector2.One, max + new Vector2(2));
            foreach (var (tree, _) in OverlappingTrees(map, bounds, tiles, Vector2i.Zero))
                QueueDel(tree);

            // Query the colony level only. Never clear child inventories, occupants
            // aboard the incoming ship, or entities attached to independent grids.
            foreach (var uid in _lookup.GetEntitiesIntersecting(map, bounds, LookupFlags.Uncontained))
            {
                var pose = Transform(uid);
                if (pose.ParentUid != map || !tiles.Contains(pose.LocalPosition.Floored()) ||
                    TerminatingOrDeleted(uid) || HasComp<MapGridComponent>(uid) ||
                    HasComp<GhostComponent>(uid) || HasComp<FTLSmashImmuneComponent>(uid) && !IsClearanceObjective(uid) ||
                    HasComp<DropshipDestinationComponent>(uid))
                    continue;

                if (HasComp<MobStateComponent>(uid))
                    Crush(uid);
                else if (!HasComp<ActorComponent>(uid) && (pose.Anchored || HasComp<PhysicsComponent>(uid)))
                    QueueDel(uid);
            }

            if (!TryComp<MapGridComponent>(map, out var terrain))
                continue;

            foreach (var (id, decal) in _decals.GetDecalsIntersecting(map, bounds))
            {
                if (tiles.Contains((decal.Coordinates + new Vector2(0.5f)).Floored()))
                    _decals.RemoveDecal(map, id);
            }
            var cleared = new List<(Vector2i, Tile)>();
            foreach (var tile in tiles)
            {
                if (!_map.GetTileRef(map, terrain, tile).Tile.IsEmpty)
                    cleared.Add((tile, Tile.Empty));
            }
            if (cleared.Count != 0)
                _map.SetTiles(map, terrain, cleared);
        }

        void Crush(EntityUid mob) =>
            _damage.TryChangeDamage(mob, new DamageSpecifier { DamageDict = { ["Blunt"] = 1000 } }, true, origin: ship);

        void AddDeck(EntityUid deck, EntityUid map, Vector2 position, Angle angle)
        {
            if (map == ground || !TryComp<MapGridComponent>(deck, out var grid))
                return;
            if (!footprints.TryGetValue(map, out var mask))
                footprints[map] = mask = new HashSet<Vector2i>();
            var matrix = Matrix3x2.CreateRotation((float) angle.Theta) * Matrix3x2.CreateTranslation(position);
            foreach (var tile in _map.GetAllTiles(deck, grid))
                Project(tile.GridIndices);

            // The mapped areas include the open dropship berths and stairwells
            // even when no floor or craft occupies them. Exterior cutouts have no area.
            if (HasComp<CMUSericaDeckComponent>(deck) && TryComp<AreaGridComponent>(deck, out var areas))
            {
                foreach (var tile in areas.Areas.Keys)
                    Project(tile);
            }

            void Project(Vector2i tile)
            {
                var center = Vector2.Transform(tile + new Vector2(0.5f), matrix);
                mask.Add(center.Floored());
            }
        }
    }
}
