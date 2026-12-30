using Content.Shared.CMU14.Weather;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Fluids.Components;
using Content.Shared.FixedPoint;
using Content.Shared.StatusEffectNew.Components;
using Content.Shared.Weather;
using Robust.Shared.Timing;

namespace Content.Server.CMU14.Weather;

/// <summary>
/// Wash a little of every reagent away, only from puddles exposed to active rain. On maps with a weather cycle
/// this waits for the first dropship, the same as decals.
/// </summary>
public sealed partial class CMURainWashSystem : EntitySystem
{
    [Dependency] private SharedWeatherSystem _weather = default!;
    [Dependency] private CMUWeatherSystem _cmuWeather = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private IGameTiming _timing = default!;

    private readonly Dictionary<EntityUid, float> _rates = new();
    private TimeSpan _nextWash;

    public override void Update(float frameTime)
    {
        if (_timing.CurTime < _nextWash)
            return;

        _nextWash = _timing.CurTime + TimeSpan.FromSeconds(10);
        _rates.Clear();
        var weather = EntityQueryEnumerator<CMURainWashComponent, StatusEffectComponent, TransformComponent>();
        while (weather.MoveNext(out var uid, out var rain, out var status, out var xform))
        {
            var rate = rain.UnitsPerTick * _weather.GetWeatherPercent((uid, status));
            if (rate > 0 && (!_cmuWeather.TryGetCycle(xform.MapID, out var cycle) || cycle.Comp.FirstDropComplete))
                _rates[xform.ParentUid] = Math.Max(rate, _rates.GetValueOrDefault(xform.ParentUid));
        }

        if (_rates.Count == 0)
            return;

        var puddles = EntityQueryEnumerator<PuddleComponent, TransformComponent>();
        while (puddles.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapUid is not { } map || !_rates.TryGetValue(map, out var rate) ||
                !_cmuWeather.IsWeatherExposed(uid) ||
                !_solutions.TryGetSolution(uid, "puddle", out var solution, out var contents))
                continue;

            _solutions.SplitSolution(solution.Value, FixedPoint2.Min(contents.Volume, FixedPoint2.New(rate)));
        }
    }
}
