using System.Numerics;

namespace Content.Shared.CMU14.ArmoredWarfare;

/// <summary>The outlines armor is judged against, in a frame whose front faces local -Y.</summary>
public static class ArmoredShapes
{
    /// <summary>
    ///     A turret's outline: a square of half-side <paramref name="half"/> whose front is a nose of two plates
    ///     meeting on the centre line at <paramref name="apexDegrees"/>, so each leans back by half of what the apex
    ///     falls short of 180°. Counter-clockwise, starting at the nose.
    /// </summary>
    public static Vector2[] TurretOutline(float half, float apexDegrees)
    {
        // Kept short of 60° so each plate still faces more forward than sideways.
        var lean = MathHelper.DegreesToRadians(Math.Clamp((180f - apexDegrees) / 2f, 0f, 55f));
        var nose = -half - half * MathF.Tan(lean);
        return
        [
            new Vector2(0, nose),
            new Vector2(half, -half),
            new Vector2(half, half),
            new Vector2(-half, half),
            new Vector2(-half, -half),
        ];
    }

    /// <summary>
    ///     Where a path through <paramref name="point"/> along <paramref name="velocity"/> crosses into a convex
    ///     counter-clockwise outline, the outward normal of the edge it crosses, and how close that is to the edge's
    ///     nearer end. A point already inside is traced back out the way it came. False when the path misses.
    /// </summary>
    public static bool TryEntry(Vector2[] outline, Vector2 point, Vector2 velocity, out Vector2 entry,
        out Vector2 normal, out float fromCorner)
    {
        entry = default;
        normal = default;
        fromCorner = 0f;
        if (velocity.LengthSquared() < 0.0001f || outline.Length < 3)
            return false;

        // From inside, the edge the path came in through is the one it leaves by going backwards.
        var inside = true;
        for (var i = 0; i < outline.Length; i++)
        {
            if (Vector2.Dot(EdgeNormal(outline, i), point - outline[i]) > 0f)
            {
                inside = false;
                break;
            }
        }

        var ray = inside ? -velocity : velocity;
        var enter = float.NegativeInfinity;
        var exit = float.PositiveInfinity;
        int enterEdge = -1, exitEdge = -1;
        for (var i = 0; i < outline.Length; i++)
        {
            var edgeNormal = EdgeNormal(outline, i);
            var along = Vector2.Dot(edgeNormal, ray);
            var gap = Vector2.Dot(edgeNormal, outline[i] - point);
            if (MathF.Abs(along) < 0.0001f)
            {
                if (gap < 0f)
                    return false;

                continue;
            }

            var t = gap / along;
            if (along < 0f)
            {
                if (t > enter)
                {
                    enter = t;
                    enterEdge = i;
                }
            }
            else if (t < exit)
            {
                exit = t;
                exitEdge = i;
            }
        }

        var edge = inside ? exitEdge : enterEdge;
        var at = inside ? exit : enter;
        if (edge < 0 || !inside && (enter > exit || exit < 0f))
            return false;

        entry = point + ray * at;
        normal = EdgeNormal(outline, edge);
        var a = outline[edge];
        var b = outline[(edge + 1) % outline.Length];
        fromCorner = MathF.Min(Vector2.Distance(entry, a), Vector2.Distance(entry, b));
        return true;
    }

    /// <summary>The outward normal of the edge from vertex <paramref name="i"/> on a counter-clockwise outline.</summary>
    public static Vector2 EdgeNormal(Vector2[] outline, int i)
    {
        var along = outline[(i + 1) % outline.Length] - outline[i];
        return along.LengthSquared() < 0.000001f ? Vector2.Zero : Vector2.Normalize(new Vector2(along.Y, -along.X));
    }
}
