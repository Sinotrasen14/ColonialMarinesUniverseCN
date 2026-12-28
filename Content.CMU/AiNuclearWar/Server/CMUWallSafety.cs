namespace Content.Server.CMU14.Xenomorphs.Swarm;

public enum CMUBuildTile : byte
{
    /// <summary>Nobody walks here: a wall, or no floor.</summary>
    Closed,

    /// <summary>Something is in the way that may open or go away, like a door or a crate.</summary>
    Unsure,

    /// <summary>Xenos can walk here. A resin door of their hive counts.</summary>
    Open,
}

/// <summary>Decides whether a wall leaves every way open that xenos had before.</summary>
public static class CMUWallSafety
{
    /// <summary>The tiles around one, in a circle, so that each shares a side with the next. Even ones share a side with the middle.</summary>
    private static readonly Vector2i[] Around =
    [
        new(1, 0), new(1, 1), new(0, 1), new(-1, 1), new(-1, 0), new(-1, -1), new(0, -1), new(1, -1),
    ];

    /// <summary>
    ///     Whether the neighbors of a tile can still reach each other around it once it is walled off. Every way
    ///     through the tile enters from one of them and leaves by another, so if this holds for each wall as it goes
    ///     up, no number of walls ever cuts off anything.
    /// </summary>
    public static bool KeepsWaysOpen(Vector2i tile, Func<Vector2i, CMUBuildTile> at)
    {
        var around = new CMUBuildTile[Around.Length];
        var neighbors = 0;
        for (var i = 0; i < Around.Length; i++)
        {
            around[i] = at(tile + Around[i]);
            if (i % 2 == 0 && around[i] != CMUBuildTile.Closed)
                neighbors++;
        }

        // A dead end leads nowhere.
        if (neighbors <= 1)
            return true;

        // One unbroken stretch of open tiles has to touch all of them. Unsure ones may be its ends, not its middle.
        for (var start = 0; start < Around.Length; start++)
        {
            if (around[start] != CMUBuildTile.Open)
                continue;

            var touched = new bool[Around.Length];
            foreach (var step in new[] { 1, Around.Length - 1 })
            {
                var i = start;
                for (var count = 0; count < Around.Length; count++)
                {
                    touched[i] = true;
                    if (around[i] != CMUBuildTile.Open)
                        break;
                    i = (i + step) % Around.Length;
                }
            }

            var reached = 0;
            for (var i = 0; i < Around.Length; i += 2)
            {
                if (touched[i] && around[i] != CMUBuildTile.Closed)
                    reached++;
            }

            if (reached == neighbors)
                return true;
        }

        return false;
    }
}
