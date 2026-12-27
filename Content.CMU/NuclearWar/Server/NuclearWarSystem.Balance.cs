using Content.Server.Chat.Managers;
using Content.Shared._RMC14.Xenonids;
using Content.Shared._RMC14.Xenonids.Parasite;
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

    private void UpdateBalance(CMUNuclearWarRuleComponent rule)
    {
        if (!_cfg.GetCVar(AU14CCVars.AutoBalance))
        {
            rule.NextBalanceCheck = default;
            rule.BalanceVerdict = default;
            SetBalanceShift(0);
            return;
        }

        if (Timing.CurTime < rule.NextBalanceCheck || GetBalanceScore() is not { } score)
            return;

        rule.NextBalanceCheck = Timing.CurTime + BalanceCheckInterval;
        var shift = score.NextShift(_cfg.GetCVar(AU14CCVars.XenoBalanceShift));
        SetBalanceShift(shift);
        // The shift moves nearly every minute; only a new verdict is worth telling.
        if (rule.BalanceVerdict == score.Verdict)
            return;

        rule.BalanceVerdict = score.Verdict;
        _adminLog.Add(LogType.Action, LogImpact.Medium,
            $"Automatic balance set the xeno shift to {shift} at {score.GovforPoints} govfor and {score.XenoPoints} xeno points");
        _chat.SendAdminAnnouncement(Loc.GetString("cmu-dynamic-balance-announcement", ("verdict", score.VerdictText),
            ("shift", CMUBalanceScore.ShiftText(shift))));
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

        int ground = 0, ship = 0, xenos = 0, xenoPoints = 0;
        var query = EntityQueryEnumerator<MobStateComponent, MindContainerComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var mob, out var mind, out var transform))
        {
            if (mob.CurrentState == MobState.Dead || !mind.HasMind)
                continue;

            if (TryComp(uid, out XenoComponent? xeno))
            {
                if (!IsHiveFighter(uid) || HasComp<XenoParasiteComponent>(uid))
                    continue;

                xenos++;
                xenoPoints += CMUBalanceScore.TierPoints(xeno.DisplayTier);
            }
            else if (Marine(uid) && !_threat.IsEliminated(uid, mob))
            {
                if (_planet.IsOnPlanetLevel(transform))
                    ground++;
                else
                    ship++;
            }
        }

        return new CMUBalanceScore(ground, ship, xenos, xenoPoints);
    }
}
