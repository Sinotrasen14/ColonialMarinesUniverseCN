using Content.Shared.CMU14.NuclearWar;
using Content.Shared.CMU14.RoundStatistics;
using Content.Shared.Tools;
using Robust.Shared.Prototypes;

namespace Content.Server.CMU14.NuclearWar;

[RegisterComponent]
public sealed partial class CMUNuclearWarRuleComponent : Component
{
    [DataField] public bool Crash;
    /// <summary>Given at spawn to everyone with a govfor job.</summary>
    [DataField] public EntProtoId? StarterTablet;
    /// <summary>Enough govfor were alive at once for the hive to have a Queen. Never goes back.</summary>
    public bool QueenUnlocked;
    public EntityUid? CrashShip;
    public TimeSpan CrashNextLarvaCheck;
    public bool CrashHivePrepared;
    public readonly HashSet<EntityUid> CrashInitialLarvae = new();
    public readonly List<EntityUid> Printers = new();
    public EntityUid? Target;
    public TimeSpan? Deadline;
    public bool BombDetonated;
    /// <summary>The detonation sound is playing; the deadline has moved to where it ends.</summary>
    public bool DetonationStarted;
    public EntityUid? DetonationAudio;
    /// <summary>The music played at the start of the countdown and during its final stage.</summary>
    public EntityUid? StartMusic;
    public EntityUid? StageMusic;
    public bool StageMusicPlayed;
    /// <summary>When the bomb beeps next during the countdown.</summary>
    public TimeSpan NextBeep;
    /// <summary>The hive has grown its King or crusher cocoon; only the first countdown of a round grows one.</summary>
    public bool CocoonSpawned;
    /// <summary>The hive has heard the five- and one-minute warnings for the current countdown.</summary>
    public bool XenoWarnedFive;
    public bool XenoWarnedOne;
    public TimeSpan NextUpdate;
    public bool HadMarines;
    public bool HadXenos;
    public readonly NuclearHiveCycle Cycle = new();
    public int FinalRevision;
    public bool Hijacked;
    /// <summary>Surface reactors the hive can corrupt, counted at setup.</summary>
    public int Reactors;
    /// <summary>Fractional passive and reactor income carried between seconds.</summary>
    public double PendingResin;
    public double PendingReactorResin;
    /// <summary>What each side earned since the last income report.</summary>
    public readonly NuclearIncome Funds = new();
    public readonly NuclearIncome Resin = new();
    /// <summary>What each living marine was paid personally since the last income report.</summary>
    public int PersonalFunds;
    public TimeSpan NextIncomeReport;
    public TimeSpan NextBalanceCheck;
    /// <summary>The verdict admins last heard.</summary>
    public CMUBalanceVerdict BalanceVerdict;
    /// <summary>The balance checks of the round, for the chart in the dynamic balance panel.</summary>
    public readonly List<CMUBalanceSample> BalanceHistory = new();

    public CMURoundStatisticsWinner? CheckElimination(bool marines, bool xenos)
    {
        HadMarines |= marines;
        HadXenos |= xenos;
        if (BombDetonated)
            return null;

        if (HadXenos && !xenos)
            return HadMarines && !marines ? CMURoundStatisticsWinner.Draw : CMURoundStatisticsWinner.Govfor;

        // A running final objective survives its defenders until the hive reverses it.
        if (HadMarines && !marines && Deadline == null)
            return CMURoundStatisticsWinner.Xeno;

        return null;
    }

    public bool TryReverse(TimeSpan now, int revision)
    {
        if (Deadline is not { } end || now >= end || revision != FinalRevision)
            return false;

        Deadline = null;
        FinalRevision++;
        return true;
    }
    public bool Finished;
}

/// <summary>The welder, screwdriver and wrench steps that bring a broken drill back up.</summary>
public sealed class NuclearRepair
{
    private static readonly (ProtoId<ToolQualityPrototype> Quality, string Hint)[] Repairs =
    [
        ("Welding", "cmu-nw-repair-weld"),
        ("Screwing", "cmu-nw-repair-screw"),
        ("Anchoring", "cmu-nw-repair-wrench"),
    ];

    private int _step;
    public bool Broken => _step < Repairs.Length;
    public ProtoId<ToolQualityPrototype> RequiredTool => Repairs[_step].Quality;
    public string Hint => Repairs[_step].Hint;

    public void Advance() => _step++;
    public void Reset() => _step = 0;
}

[RegisterComponent]
public sealed partial class CMUNuclearPrinterComponent : Component
{
    [DataField(required: true)] public string Channel = default!;
    public int Completed;
    /// <summary>Stages needed before the disk can print. Admins can change it; a stage's length stays the same.</summary>
    public int Total = NuclearRules.Stages;
    public int Revision;
    public TimeSpan? StageEnd;
    public readonly List<EntityUid> Disks = new();
    public bool Submitted;
    public bool Printed;
    public bool CanRun => StageEnd == null && (!Submitted || Completed >= Total);

    public float Progress(TimeSpan now)
    {
        var fraction = StageEnd is { } end
            ? Math.Clamp(1 - (end - now).TotalSeconds / NuclearRules.StageSeconds, 0, 1)
            : 0;
        return (float) ((Completed + fraction) / Total);
    }

    /// <summary>Returns the reward before <see cref="NuclearRules.ScaledReward"/>, or 0 if no stage finished.</summary>
    public int CompleteStageAndGetReward(TimeSpan now)
    {
        if (StageEnd is not { } end || now < end || Completed >= Total)
            return 0;

        Completed++;
        Revision++;
        StageEnd = null;
        return Completed == Total ? NuclearRules.FinalStageReward : NuclearRules.StageReward;
    }

    /// <summary>
    ///     Changes the stage count, keeping it within 1 and <see cref="NuclearRules.MaxStages"/>. Stages already done
    ///     past the new count are dropped, and a running stage stops when no stage is left to run.
    /// </summary>
    public void SetTotal(int total)
    {
        Total = Math.Clamp(total, 1, NuclearRules.MaxStages);
        if (Completed >= Total)
        {
            Completed = Total;
            StageEnd = null;
        }

        Revision++;
    }

    /// <summary>Power loss or a xeno drops the running segment. Finished ones stay, and it can be run again at once.</summary>
    public bool AbortStage()
    {
        if (StageEnd == null)
            return false;

        StageEnd = null;
        Revision++;
        return true;
    }
}

[RegisterComponent]
public sealed partial class CMUNuclearDrillComponent : Component
{
    /// <summary>Paid into govfor's requisitions for every minute it runs.</summary>
    [DataField(required: true)] public int Income;
    /// <summary>Its tactical map icon, without the _on or _off ending.</summary>
    [DataField(required: true)] public string MapState = default!;

    public readonly NuclearRepair Repair = new();
    public int Revision;
    public TimeSpan NextIncome;
    public bool Running => !Repair.Broken;
    /// <summary>Xeno slashes taken since it last started.</summary>
    public int Slashes;

    /// <summary>Returns whether this slash is the one that wrecks the drill.</summary>
    public bool Slash() => Running && ++Slashes >= NuclearRules.DrillSlashes;

    /// <summary>The last step starts the drill, which first pays a full minute later.</summary>
    public void CompleteRepairStep(TimeSpan now)
    {
        if (!Repair.Broken)
            return;

        Repair.Advance();
        Revision++;
        if (Running)
            NextIncome = now + TimeSpan.FromSeconds(NuclearRules.DrillIncomeSeconds);
    }

    /// <summary>Returns the income of the minute that just ended, or 0.</summary>
    public int CollectIncome(TimeSpan now)
    {
        if (!Running || now < NextIncome)
            return 0;

        NextIncome += TimeSpan.FromSeconds(NuclearRules.DrillIncomeSeconds);
        return Income;
    }

    public void Break()
    {
        Repair.Reset();
        Slashes = 0;
        Revision++;
    }
}

[RegisterComponent]
public sealed partial class CMUNuclearTargetComponent : Component
{
    public bool Safety = true;
}
