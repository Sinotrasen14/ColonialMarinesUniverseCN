namespace Content.Server.CMU14.AiNuclearWar;

/// <summary>Picks the sides squads attack from.</summary>
public static class CMUAttackAngles
{
    /// <summary>The side farthest from those other squads take, or the closest to the front for the first one.</summary>
    /// <param name="front">Where the squad comes from.</param>
    /// <returns>Null when there is no side to choose.</returns>
    public static float? Pick(List<float> used, List<float> candidates, float front)
    {
        float? best = null;
        var bestScore = float.MinValue;
        foreach (var candidate in candidates)
        {
            // Of two sides as good, the one with less of a detour.
            var score = -Between(candidate, front) / 100;
            if (used.Count == 0)
                score *= 100;
            else
            {
                var nearest = MathF.PI;
                foreach (var other in used)
                    nearest = Math.Min(nearest, Between(candidate, other));
                score += nearest;
            }

            if (score <= bestScore)
                continue;

            best = candidate;
            bestScore = score;
        }

        return best;
    }

    /// <summary>The angle between two directions, from 0 to pi.</summary>
    public static float Between(float a, float b)
    {
        var turn = Math.Abs(a - b) % MathF.Tau;
        return turn > MathF.PI ? MathF.Tau - turn : turn;
    }

    /// <summary>How many squads so many raiders make.</summary>
    public static int Squads(int raiders, int most, int smallest) => Math.Clamp(raiders / smallest, 1, Math.Max(1, most));
}
