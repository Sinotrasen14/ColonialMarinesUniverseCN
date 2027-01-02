using Content.Server.CMU14.NuclearWar;
using Content.Shared._RMC14.Xenonids.Construction;

namespace Content.Server.CMU14.Ship.Serica;

public sealed partial class CMUSericaSystem
{
    [Dependency] private NuclearWarSystem _nuclear = default!;

    /// <summary>
    ///     In Nuclear War the ship may not come down on the bomb, a printer or a drill, which the round needs, nor on
    ///     the hive's core or silos, which one landing would otherwise wipe out. The latter does not say where they are.
    /// </summary>
    private LandingIssue? NuclearConflict(CMUSericaFlightComponent data, Vector2i target)
    {
        if (!_nuclear.IsWarRunning())
            return null;

        if ((Covered<CMUNuclearTargetComponent>(data, target) ?? Covered<CMUNuclearPrinterComponent>(data, target) ??
             Covered<CMUNuclearDrillComponent>(data, target)) is { } tile)
            return new LandingIssue("cmu-serica-nuclear-site", tile);

        if (Covered<HiveCoreComponent>(data, target) != null || Covered<CMUHiveSiloComponent>(data, target) != null)
            return new LandingIssue("cmu-serica-unstable-ground");

        return null;
    }

    /// <summary>The tile of the first such entity that the ship would cover at the target, on any of its levels.</summary>
    private Vector2i? Covered<T>(CMUSericaFlightComponent data, Vector2i target) where T : Component
    {
        var query = EntityQueryEnumerator<T, TransformComponent>();
        while (query.MoveNext(out _, out _, out var xform))
        {
            if (xform.GridUid is { } grid && data.Decks.Contains(grid))
                continue;

            for (var level = 0; level < data.LandingMasks.Count; level++)
            {
                if (level == 0 ? xform.MapUid != Transform(data.Surface).MapUid :
                    !_levels.TryMapOffset((data.Surface, null), level, out var upper) || xform.MapUid != upper.Value.Owner)
                    continue;

                var tile = _transform.GetWorldPosition(xform).Floored();
                if (data.LandingMasks[level].Contains(tile - target))
                    return tile;
                break;
            }
        }

        return null;
    }

    /// <summary>Seconds left on Nuclear War's own bomb, unless it is aboard the ship.</summary>
    private float? NuclearSeconds(CMUSericaFlightComponent data)
    {
        if (_nuclear.CountdownSeconds(out var bomb) is not { } seconds ||
            Transform(bomb).GridUid is { } grid && data.Decks.Contains(grid))
            return null;

        return seconds;
    }
}
