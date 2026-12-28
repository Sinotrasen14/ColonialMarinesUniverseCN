using Content.Shared.CMU14.NuclearWar;

namespace Content.Server.CMU14.NuclearWar;

public sealed class NuclearHiveCycle
{
    private const int ReserveLimit = 5;
    private const double PointsPerLarva = 10;
    private const double PointsPerHumanPerMinute = 0.035;
    private const double StructureWeight = 1.75;
    private const double NuclearWarMultiplier = 2;
    private static readonly TimeSpan ScanInterval = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan CollapseDelay = TimeSpan.FromMinutes(5);
    private TimeSpan _nextScan = ScanInterval;
    private TimeSpan? _establishBy;
    private TimeSpan? _lastTick;
    public TimeSpan? CollapseAt { get; private set; }
    private double _larvaPoints;

    public bool ScanDue(TimeSpan roundDuration)
    {
        if (roundDuration < _nextScan)
            return false;

        do
            _nextScan += ScanInterval;
        while (_nextScan <= roundDuration);
        return true;
    }

    /// <summary>
    ///     Advances collapse and larva production. Like TGMC, a corrupted reactor holds off the collapse as a hive
    ///     structure does, but only hive structures produce larva.
    /// </summary>
    public int Tick(TimeSpan now, int structures, int activeHumans, int livingXenos, int reserves,
        int corruptedReactors = 0, int humansPerXeno = NuclearRules.HumansPerXeno)
    {
        _establishBy ??= now + CollapseDelay;
        var elapsed = (now - (_lastTick ?? now)).TotalSeconds;
        _lastTick = now;
        if (structures == 0 && corruptedReactors == 0)
        {
            if (now >= _establishBy)
                CollapseAt ??= now + CollapseDelay;
            return 0;
        }

        _establishBy = now;
        CollapseAt = null;
        if (structures == 0)
            return 0;

        var availableSlots = ReserveLimit - reserves;
        if (availableSlots <= 0 || activeHumans == 0 || elapsed <= 0)
            return 0;

        var rate = PointsPerMinute(structures, activeHumans, livingXenos + reserves, humansPerXeno);
        _larvaPoints = Math.Min(_larvaPoints + elapsed * rate / 60, availableSlots * PointsPerLarva);
        var gained = (int) (_larvaPoints / PointsPerLarva);
        _larvaPoints -= gained * PointsPerLarva;
        return gained;
    }

    // TGMC Nuclear War silo production, using this mode's hive structures in place of silos.
    public static double PointsPerMinute(int structures, int activeHumans, int xenosWithReserves,
        int humansPerXeno = NuclearRules.HumansPerXeno)
    {
        if (structures == 0 || activeHumans == 0)
            return 0;

        var structureMultiplier = (structures + StructureWeight) / (1 + StructureWeight);
        var populationMultiplier = xenosWithReserves == 0
            ? 1
            : Math.Clamp(activeHumans / ((double) xenosWithReserves * humansPerXeno), 0.7, 1);
        return structureMultiplier * PointsPerHumanPerMinute * activeHumans * NuclearWarMultiplier * populationMultiplier;
    }

    public int SecondsLeft(TimeSpan now) =>
        CollapseAt is { } end ? Math.Max(0, (int) Math.Ceiling((end - now).TotalSeconds)) : 0;
}
