using System.Linq;
using Content.Shared._RMC14.Areas;
using Content.Shared._RMC14.TacticalMap;
using Content.Shared.CMU14.NuclearWar;
using Robust.Shared.Map;

namespace Content.Server.CMU14.NuclearWar;

public sealed partial class NuclearWarSystem
{
    [Dependency] private AreaInfoSystem _areaInfo = default!;

    /// <summary>
    ///     Area protection level, as players see it in the area info, from which a marker counts as a cave site:
    ///     3 blocks close air support, 4 orbital bombardment. A destructible roof that CAS can strike shows 2.
    /// </summary>
    private const int CaveLevel = AreaSystem.CMUTierBlocksCAS;

    /// <summary>
    ///     One printer in a cave, two outdoors, and the bomb in a second cave. A map with a single cave
    ///     gives it to the bomb and puts every printer outdoors. Otherwise falls back to any markers, then
    ///     to the legacy Solaris Ridge locations; null when the map can't host the war at all.
    /// </summary>
    private (List<EntityCoordinates> Printers, EntityCoordinates Bomb)? ChooseSites(EntityUid grid)
    {
        var markers = new HashSet<EntityCoordinates>();
        var query = EntityQueryEnumerator<CMUNuclearPrinterSpawnPointComponent, TransformComponent>();
        while (query.MoveNext(out _, out _, out var transform))
        {
            if (transform.ParentUid == grid)
                markers.Add(transform.Coordinates);
        }

        var caves = new List<EntityCoordinates>();
        var outdoors = new List<EntityCoordinates>();
        foreach (var site in markers)
        {
            var level = _areaInfo.CMUGetProtectionLevel(site);
            (level >= CaveLevel ? caves : outdoors).Add(site);
            Log.Info($"Nuclear War site {site.Position} has area protection level {level}.");
        }

        RobustRandom.Shuffle(caves);
        RobustRandom.Shuffle(outdoors);
        var needed = NuclearRules.Channels.Length;
        if (caves.Count >= 2 && outdoors.Count >= needed - 1)
        {
            var printers = outdoors.Take(needed - 1).Prepend(caves[0]).ToList();
            RobustRandom.Shuffle(printers);
            return (printers, caves[1]);
        }

        if (caves.Count == 1 && outdoors.Count >= needed)
            return (outdoors.Take(needed).ToList(), caves[0]);

        if (markers.Count > 0)
        {
            Log.Warning($"{_surfaceMap} has {caves.Count} cave and {outdoors.Count} outdoor nuclear spawn points, " +
                        $"but needs 2 cave and {needed - 1} outdoor, or 1 cave and {needed} outdoor. Falling back.");
        }

        if (markers.Count > needed)
        {
            var any = markers.ToList();
            RobustRandom.Shuffle(any);
            return (any.Take(needed).ToList(), any[needed]);
        }

        // Older Solaris maps do not have markers; nothing else has a known layout to fall back to.
        if (_surfaceMap != "SolarisRidgeNuclear")
            return null;

        var legacyBomb = new EntityCoordinates(grid, 52.5f, -110.5f);
        if (markers.Count == needed)
        {
            var any = markers.ToList();
            RobustRandom.Shuffle(any);
            return (any, legacyBomb);
        }

        var legacy = new List<EntityCoordinates>
        {
            new(grid, 125.5f, -61.5f),
            new(grid, 55.5f, -173.5f),
            new(grid, 115.5f, -161.5f),
        };
        RobustRandom.Shuffle(legacy);
        return (legacy, legacyBomb);
    }
}
