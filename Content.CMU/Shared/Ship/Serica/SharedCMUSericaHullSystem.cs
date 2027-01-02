using Content.Shared._RMC14.Areas;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Shared.CMU14.Ship.Serica;

/// <summary>A landed deck and the terrain below it have distinct grid coordinates.</summary>
public sealed class SharedCMUSericaHullSystem : EntitySystem
{
    [Dependency] private AreaSystem _areas = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    public bool Covers(EntityCoordinates point)
    {
        if (!point.IsValid(EntityManager))
            return false;

        var world = _transform.ToMapCoordinates(point);
        var decks = EntityQueryEnumerator<CMUSericaDeckComponent, MapGridComponent, TransformComponent>();
        while (decks.MoveNext(out var uid, out _, out var grid, out var pose))
        {
            if (pose.MapID == world.MapId &&
                ContainsTile((uid, grid), _maps.WorldToTile(uid, grid, world.Position)))
                return true;
        }
        return false;
    }

    // Use the authored deck, including its open berths. The empty corners of
    // the landing rectangle are still colony terrain.
    public bool ContainsTile(Entity<MapGridComponent> deck, Vector2i tile)
    {
        return HasComp<CMUSericaDeckComponent>(deck) &&
               (_maps.TryGetTileRef(deck, deck, tile, out var floor) && !floor.Tile.IsEmpty ||
                _areas.TryGetArea((deck.Owner, deck.Comp, null), tile, out _, out _));
    }
}
