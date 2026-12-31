using System.Numerics;
using Content.Shared.Light.Components;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Shared.CMU14.Weather;

/// <summary>
///     Decides what weather reaches: open sky, an area that allows weather, no tent or tree over it.
/// </summary>
public sealed partial class CMUWeatherSystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedContainerSystem _container = default!;

    // Bounds of every weather blocker, gathered at most once a tick.
    private readonly List<(MapId Map, Box2 Bounds)> _weatherBlockers = new();
    private GameTick _weatherBlockersTick;

    /// <summary>
    ///     Whether weather reaches this entity: its tile is open to the sky, no weather blocker is over it,
    ///     and it is not inside anything.
    /// </summary>
    public bool IsWeatherExposed(EntityUid uid)
    {
        if (!TryComp(uid, out TransformComponent? xform) || _container.IsEntityInContainer(uid))
            return false;

        if (!TryGetWeatherTile(uid, xform, out var grid, out var tile))
            return false;

        if (IsUnderWeatherBlocker(xform.MapID, _transform.GetMapCoordinates(uid, xform).Position))
            return false;

        return _weather.CanWeatherAffect(new Entity<MapGridComponent?, RoofComponent?>(grid.Owner, grid.Comp, null), tile);
    }

    /// <summary>
    ///     Whether weather reaches this spot on a grid.
    /// </summary>
    public bool IsWeatherExposed(Entity<MapGridComponent> grid, Vector2i indices)
    {
        return _mapSystem.TryGetTileRef(grid, grid.Comp, indices, out var tile) &&
               !tile.Tile.IsEmpty &&
               _weather.CanWeatherAffect(new Entity<MapGridComponent?, RoofComponent?>(grid.Owner, grid.Comp, null), tile) &&
               !IsUnderWeatherBlocker(Transform(grid).MapID,
                   _transform.ToMapCoordinates(_mapSystem.GridTileToLocal(grid, grid.Comp, indices)).Position);
    }

    private bool IsUnderWeatherBlocker(MapId mapId, Vector2 position)
    {
        // Blockers use their whole bounds, the same as the rain overlay. A physics lookup would only find
        // a tent's walls and miss anyone standing inside it.
        if (_weatherBlockersTick != _timing.CurTick)
        {
            _weatherBlockersTick = _timing.CurTick;
            _weatherBlockers.Clear();
            var query = EntityQueryEnumerator<CMUBlockWeatherComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out _, out var xform))
            {
                var bounds = _lookup.GetAABBNoContainer(uid,
                    _transform.GetWorldPosition(xform),
                    _transform.GetWorldRotation(xform));
                _weatherBlockers.Add((xform.MapID, bounds));
            }
        }

        foreach (var (map, bounds) in _weatherBlockers)
        {
            if (map == mapId && bounds.Contains(position))
                return true;
        }

        return false;
    }

    private bool TryGetWeatherTile(EntityUid uid, TransformComponent xform, out Entity<MapGridComponent> grid, out TileRef tile)
    {
        grid = default;
        tile = default;

        var coords = _transform.GetMoverCoordinates(uid, xform);
        if (_transform.GetGrid(coords) is not { } gridUid ||
            !TryComp(gridUid, out MapGridComponent? gridComp) ||
            !_mapSystem.TryGetTileRef(gridUid, gridComp, coords, out tile))
        {
            return false;
        }

        grid = (gridUid, gridComp);
        return true;
    }

    /// <summary>
    ///     Every map the cycle's weather covers: its own map and the rest of its z-network.
    /// </summary>
    public HashSet<MapId> GetCycleMapIds(EntityUid cycle)
    {
        return _zLevels.GetAllNetworkMapIds(Transform(cycle).MapID);
    }

    /// <summary>
    ///     Whether rain is falling on this entity.
    /// </summary>
    public bool IsRainedOn(EntityUid uid)
    {
        return _statusEffects.HasEffectComp<CMURainWashComponent>(Transform(uid).MapUid) && IsWeatherExposed(uid);
    }

    /// <summary>
    ///     Whether weather can reach this tile: no roof, the area allows weather and nothing anchored blocks it.
    ///     Renderers can pass a roof result they already resolved for the batch.
    /// </summary>
    public bool CanWeatherAffectArea(EntityUid uid, MapGridComponent grid, TileRef tileRef,
        RoofComponent? roofComp = null, bool? roofed = null)
    {
        if (roofed ?? (Resolve(uid, ref roofComp, false) && _roof.IsRooved((uid, grid, roofComp), tileRef.GridIndices)))
            return false;

        if (!_area.IsWeatherEnabled((uid, grid), tileRef.GridIndices))
            return false;

        var anchoredEntities = _mapSystem.GetAnchoredEntities(uid, grid, tileRef.GridIndices);
        while (anchoredEntities.MoveNext(out var ent))
        {
            if (_blockQuery.HasComponent(ent.Value))
                return false;
        }

        return true;
    }
}
