using System.Numerics;

namespace Content.Server.CMU14.Xenomorphs.Swarm;

/// <summary>Has the AI hive plan its long ways around places where its xenos have lately died.</summary>
public sealed partial class CMUQueenSwarmSystem
{
    /// <summary>Tiles from a death at which it no longer matters.</summary>
    public const float DeathReach = 6;

    /// <summary>Deaths this close to each other pile up at one place.</summary>
    private const float PileReach = 3;

    /// <summary>Further deaths at one place make it no worse.</summary>
    public const int MostDeaths = 10;

    /// <summary>Each place forgets one death as often as this.</summary>
    public static readonly TimeSpan DeathTime = TimeSpan.FromMinutes(1);

    /// <summary>How long routes are planned with the same costs.</summary>
    private static readonly TimeSpan DeathCostInterval = TimeSpan.FromSeconds(2);

    private readonly List<CMUDeathPile> _deaths = new();

    // Path searches read this on other threads while they go on, so it is replaced and never changed.
    private Dictionary<(EntityUid Grid, Vector2i Tile), float>? _deathCosts;
    private TimeSpan _nextDeathCosts;
    private float _deathCost = 15;

    /// <summary>
    ///     What each death adds to the cost of the tile it happened on, where open ground costs 1. Zero to ignore deaths.
    /// </summary>
    public float DeathCost
    {
        get => _deathCost;
        set
        {
            _deathCost = value;
            _nextDeathCosts = TimeSpan.Zero;
        }
    }

    public void NoteDeath(EntityUid member)
    {
        var xform = Transform(member);
        if (xform.GridUid is not { } grid)
            return;

        var position = _transform.ToCoordinates(grid, _transform.GetMapCoordinates(member, xform)).Position;
        FadeDeaths();
        CMUDeathPile? pile = null;
        var nearest = PileReach;
        foreach (var other in _deaths)
        {
            var distance = (other.Position - position).Length();
            if (other.Grid != grid || distance > nearest)
                continue;

            pile = other;
            nearest = distance;
        }

        if (pile == null)
            _deaths.Add(pile = new CMUDeathPile { Grid = grid, Position = position, NextFade = _timing.CurTime + DeathTime });
        pile.Deaths = Math.Min(pile.Deaths + 1, MostDeaths);
    }

    /// <summary>Where xenos of the AI hive have lately died.</summary>
    public IReadOnlyList<CMUDeathPile> DeathPiles()
    {
        FadeDeaths();
        return _deaths;
    }

    private void FadeDeaths()
    {
        foreach (var pile in _deaths)
        {
            while (pile.Deaths > 0 && pile.NextFade <= _timing.CurTime)
            {
                pile.Deaths--;
                pile.NextFade += DeathTime;
            }
        }

        _deaths.RemoveAll(pile => pile.Deaths == 0 || TerminatingOrDeleted(pile.Grid));
    }

    /// <summary>What each tile near recent deaths costs on top. Null when there is nothing to avoid.</summary>
    public IReadOnlyDictionary<(EntityUid Grid, Vector2i Tile), float>? DeathCosts()
    {
        if (_timing.CurTime < _nextDeathCosts)
            return _deathCosts;

        _nextDeathCosts = _timing.CurTime + DeathCostInterval;
        _deathCosts = null;
        FadeDeaths();
        if (_deaths.Count == 0 || DeathCost <= 0)
            return null;

        var costs = new Dictionary<(EntityUid Grid, Vector2i Tile), float>();
        var reach = (int) DeathReach;
        foreach (var pile in _deaths)
        {
            var center = pile.Position.Floored();
            for (var x = -reach; x <= reach; x++)
            {
                for (var y = -reach; y <= reach; y++)
                {
                    var near = 1 - new Vector2(x, y).Length() / DeathReach;
                    if (near <= 0)
                        continue;

                    var tile = (pile.Grid, center + new Vector2i(x, y));
                    costs[tile] = Math.Min(costs.GetValueOrDefault(tile) + near * pile.Deaths * DeathCost, MostDeaths * DeathCost);
                }
            }
        }

        _deathCosts = costs;
        return costs;
    }
}

/// <summary>Deaths of the AI hive's xenos at one place.</summary>
public sealed class CMUDeathPile
{
    public EntityUid Grid;
    public Vector2 Position;
    public int Deaths;
    public TimeSpan NextFade;
}
