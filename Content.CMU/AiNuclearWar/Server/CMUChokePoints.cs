namespace Content.Server.CMU14.Xenomorphs.Swarm;

/// <summary>Finds narrow ways, where a few walls and a door keep humans out.</summary>
public static class CMUChokePoints
{
    /// <summary>The widest way that counts as narrow.</summary>
    public const int MaxWidth = 4;

    /// <summary>Tiles between two of them, so that a long corridor is not filled up.</summary>
    public const int Spacing = 5;

    /// <summary>Narrow ways around a place, each as the row of tiles that closes it. The narrowest come first.</summary>
    /// <param name="reach">How far each tile of a row may be to each side.</param>
    /// <param name="taken">Middles of those found elsewhere, which keep others away.</param>
    public static List<List<Vector2i>> Find(Vector2i center, int reach, IEnumerable<Vector2i> taken, Func<Vector2i, CMUBuildTile> at)
    {
        var known = new Dictionary<Vector2i, CMUBuildTile>();
        var found = new List<List<Vector2i>>();
        foreach (var across in new Vector2i[] { new(1, 0), new(0, 1) })
        {
            var along = new Vector2i(across.Y, across.X);
            for (var x = -reach; x <= reach; x++)
            {
                for (var y = -reach; y <= reach; y++)
                {
                    // Each row is looked at from its first tile only.
                    var start = center + new Vector2i(x, y);
                    if (At(start) != CMUBuildTile.Open || At(start - across) != CMUBuildTile.Closed)
                        continue;

                    var row = new List<Vector2i>();
                    var tile = start;
                    while (row.Count <= MaxWidth && At(tile) == CMUBuildTile.Open)
                    {
                        row.Add(tile);
                        tile += across;
                    }

                    if (row.Count <= MaxWidth && At(tile) == CMUBuildTile.Closed && Distance(row[^1], center) <= reach &&
                        row.Exists(step => At(step + along) != CMUBuildTile.Closed && At(step - along) != CMUBuildTile.Closed))
                        found.Add(row);
                }
            }
        }

        // Farther out is better among those as narrow, as more ground lies behind it.
        found.Sort((a, b) => a.Count != b.Count
            ? a.Count.CompareTo(b.Count)
            : Distance(Middle(b), center).CompareTo(Distance(Middle(a), center)));
        var middles = new List<Vector2i>(taken);
        var chosen = new List<List<Vector2i>>();
        foreach (var row in found)
        {
            if (middles.Exists(other => Distance(other, Middle(row)) < Spacing))
                continue;

            middles.Add(Middle(row));
            chosen.Add(row);
        }

        return chosen;

        CMUBuildTile At(Vector2i tile)
        {
            if (!known.TryGetValue(tile, out var kind))
                known[tile] = kind = at(tile);
            return kind;
        }
    }

    /// <summary>Where the door of a row goes.</summary>
    public static Vector2i Middle(List<Vector2i> row) => row[row.Count / 2];

    private static int Distance(Vector2i a, Vector2i b) => Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
}
