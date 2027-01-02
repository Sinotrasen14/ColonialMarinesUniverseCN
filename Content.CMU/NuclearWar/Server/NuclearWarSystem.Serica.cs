using Content.Shared.CMU14.RoundStatistics;

namespace Content.Server.CMU14.NuclearWar;

/// <summary>What USS Serica needs to know about the war, see CMUSericaSystem.Nuclear.cs.</summary>
public sealed partial class NuclearWarSystem
{
    /// <summary>Whether Nuclear War runs, against players or the AI. Crash has its own ship.</summary>
    public bool IsWarRunning() => Active() is { Crash: false };

    /// <summary>
    ///     Decides what the carrier leaving for good means for the war; false when no war runs. A running countdown is
    ///     waited for. Once the bomb has gone off the round goes on, like with every other ship. Leaving without that
    ///     gives the planet to the hive.
    /// </summary>
    public bool TryHandleWithdrawal(out bool resolved)
    {
        resolved = false;
        if (Active() is not { Crash: false } rule)
            return false;

        if (rule.BombDetonated || rule.Hijacked)
        {
            resolved = true;
            return true;
        }

        if (rule.Deadline != null)
            return true;

        resolved = true;
        Finish(rule, CMURoundStatisticsWinner.Xeno, "cmu-nw-serica-withdrawn");
        return true;
    }
}
