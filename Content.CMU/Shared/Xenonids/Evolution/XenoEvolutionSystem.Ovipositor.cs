using Content.Shared.CMU14.Xenonids.Evolution;
using Content.Shared.FixedPoint;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Xenonids.Evolution;

public sealed partial class XenoEvolutionSystem
{
    /// <summary>The points this xeno gains each second. Both the gain itself and the evolution window use this.</summary>
    public CMUEvolutionRate CMUGetEvolutionRate(Entity<XenoEvolutionComponent> xeno)
    {
        var rate = new CMUEvolutionRate();
        var ignoresOvipositor = !xeno.Comp.RequiresGranter;

        // Overrides can overlap (for example a hive boon and the hijack surge). The strongest one counts.
        FixedPoint2? surge = null;
        var overrides = EntityQueryEnumerator<EvolutionOverrideComponent>();
        while (overrides.MoveNext(out var comp))
        {
            surge = surge is { } previous ? FixedPoint2.Max(previous, comp.Amount) : comp.Amount;
            ignoresOvipositor |= comp.IgnoreGranter;
        }

        if (surge != null)
        {
            rate.BaseKind = CMUEvolutionBase.Surge;
            rate.Base = surge.Value;
        }
        else
        {
            var early = _earlyEvoBoostBefore > _gameTicker.RoundDuration();
            rate.BaseKind = early ? CMUEvolutionBase.Early : CMUEvolutionBase.Normal;
            rate.Base = early ? xeno.Comp.EarlyPointsPerSecond : xeno.Comp.PointsPerSecond;
            AddHiveBonuses(xeno, rate);
        }

        rate.PerSecond = rate.Base;
        foreach (var source in rate.Sources)
            rate.PerSecond += source.Amount;

        rate.WithOvipositor = rate.PerSecond;

        var hive = _xenoHive.GetHive(xeno.Owner)?.Owner;
        if (!ignoresOvipositor && !CMUQueenLocked(hive) && LackingOvipositorForHive(hive) && !HasEvolutionIgnoreGranter(xeno))
        {
            rate.LackingOvipositor = true;
            rate.PerSecond = FixedPoint2.Zero;
        }

        rate.Full = xeno.Comp.Points >= xeno.Comp.Max && _gameTicker.RoundDuration() >= _evolutionAccumulatePointsBefore;
        return rate;
    }

    private void AddHiveBonuses(EntityUid xeno, CMUEvolutionRate rate)
    {
        var bonuses = EntityQueryEnumerator<EvolutionBonusComponent>();
        while (bonuses.MoveNext(out var uid, out var bonus))
        {
            if (!_xenoHive.FromSameHive(xeno, uid))
                continue;

            EntProtoId id = Prototype(uid)?.ID ?? string.Empty;
            var index = rate.Sources.FindIndex(source => source.Source == id);
            if (index < 0)
            {
                rate.Sources.Add(new CMUEvolutionSource(id, 1, bonus.Amount));
                continue;
            }

            var existing = rate.Sources[index];
            rate.Sources[index] = existing with { Count = existing.Count + 1, Amount = existing.Amount + bonus.Amount };
        }
    }

    /// <summary>Only the server knows the far away parts of the hive.</summary>
    private void CMUUpdateEvolveUi(EntityUid uid)
    {
        if (_net.IsClient || !TryComp(uid, out XenoEvolutionComponent? xeno))
            return;

        var rate = CMUGetEvolutionRate((uid, xeno));
        _ui.SetUiState(uid, XenoEvolutionUIKey.Key, new XenoEvolveBuiState(rate.LackingOvipositor, rate));
    }
}
