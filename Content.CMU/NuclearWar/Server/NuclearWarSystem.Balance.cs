using Content.Server.Chat.Managers;
using Content.Server.CMU14.XenoMutations;
using Content.Shared._RMC14.Xenonids;
using Content.Shared._RMC14.Xenonids.Parasite;
using Content.Shared.CMU14.Administration;
using Content.Shared.CMU14.CCVar;
using Content.Shared.CMU14.NuclearWar;
using Content.Shared.Database;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;

namespace Content.Server.CMU14.NuclearWar;

/// <summary>
///     The balance score in the dynamic balance panel, and the shift of the xeno multipliers against the side that is
///     ahead.
/// </summary>
public sealed partial class NuclearWarSystem
{
    [Dependency] private IChatManager _chat = default!;

    private static readonly TimeSpan BalanceCheckInterval = TimeSpan.FromMinutes(1);

    /// <summary>Four hours of checks.</summary>
    private const int BalanceHistoryLimit = 240;

    private void InitializeBalance()
    {
        // Whatever an admin sets by hand afterwards stays.
        Subs.CVar(_cfg, AU14CCVars.AutoBalance, on =>
        {
            if (!on)
                SetBalanceShift(0);
        });
    }

    private void UpdateBalance(CMUNuclearWarRuleComponent rule)
    {
        // The score only counts players, and an AI hive has none.
        if (_aiHive.Active || Timing.CurTime < rule.NextBalanceCheck || GetBalanceScore() is not { } score)
            return;

        var auto = _cfg.GetCVar(AU14CCVars.AutoBalance);
        var shift = _cfg.GetCVar(AU14CCVars.XenoBalanceShift);
        if (auto)
        {
            var step = Math.Clamp(_cfg.GetCVar(AU14CCVars.BalanceShiftStep), 0, CMUDynamicBalanceValues.MaxShiftStep);
            shift = score.NextShift(shift, step);
        }

        ApplyBalance(rule, score, shift);
        // The shift moves nearly every minute; only a new verdict is worth telling.
        if (rule.BalanceVerdict == score.Verdict)
            return;

        rule.BalanceVerdict = score.Verdict;
        if (!auto)
            return;

        _adminLog.Add(LogType.Action, LogImpact.Medium,
            $"Automatic balance set the xeno shift to {shift} at {score.GovforPoints} govfor and {score.XenoPoints} xeno points");
        _chat.SendAdminAnnouncement(Loc.GetString("cmu-dynamic-balance-announcement", ("verdict", score.VerdictText),
            ("shift", CMUBalanceScore.ShiftText(shift, _cfg.GetCVar(AU14CCVars.XenoBalanceArmor)))));
    }

    /// <summary>
    ///     Sets the shift at once. Automatic balance, while on, moves it on from there a minute later. False outside
    ///     Nuclear War and Crash.
    /// </summary>
    public bool TrySetBalanceShift(float shift)
    {
        if (!float.IsFinite(shift) || Active() is not { } rule || GetBalanceScore() is not { } score)
            return false;

        ApplyBalance(rule, score, MathF.Round(Math.Clamp(shift, -1, 1), 2));
        return true;
    }

    public List<CMUBalanceSample> GetBalanceHistory() => Active() is { } rule ? [.. rule.BalanceHistory] : [];

    private void ApplyBalance(CMUNuclearWarRuleComponent rule, CMUBalanceScore score, float shift)
    {
        rule.NextBalanceCheck = Timing.CurTime + BalanceCheckInterval;
        SetBalanceShift(shift);
        if (rule.BalanceHistory.Count >= BalanceHistoryLimit)
            rule.BalanceHistory.RemoveAt(0);
        rule.BalanceHistory.Add(new CMUBalanceSample((float) GameTicker.RoundDuration().TotalMinutes, score.Shift, shift));
    }

    private void SetBalanceShift(float shift)
    {
        if (!MathHelper.CloseTo(_cfg.GetCVar(AU14CCVars.XenoBalanceShift), shift))
            _cfg.SetCVar(AU14CCVars.XenoBalanceShift, shift);
    }

    /// <summary>
    ///     Compares the living players of both sides; null outside Nuclear War and Crash. AI minions and parasites
    ///     don't count.
    /// </summary>
    public CMUBalanceScore? GetBalanceScore()
    {
        if (Active() == null)
            return null;

        int ground = 0, ship = 0, mutations = 0;
        var tiers = new int[5];
        var query = EntityQueryEnumerator<MobStateComponent, MindContainerComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var mob, out var mind, out var transform))
        {
            if (mob.CurrentState == MobState.Dead || !mind.HasMind)
                continue;

            if (TryComp(uid, out XenoComponent? xeno))
            {
                if (!IsHiveFighter(uid) || HasComp<XenoParasiteComponent>(uid))
                    continue;

                tiers[Math.Clamp(xeno.DisplayTier, 0, 4)]++;
                mutations += CompOrNull<CMUBiomassComponent>(uid)?.Mutations.Count ?? 0;
            }
            else if (Marine(uid) && !_threat.IsEliminated(uid, mob))
            {
                if (_planet.IsOnPlanetLevel(transform))
                    ground++;
                else
                    ship++;
            }
        }

        return new CMUBalanceScore(CMUBalanceWeights.Read(_cfg), ground, ship,
            tiers[0], tiers[1], tiers[2], tiers[3], tiers[4], mutations);
    }
}
