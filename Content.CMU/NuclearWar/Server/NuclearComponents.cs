using Content.Shared.CMU14.NuclearWar;
using Content.Shared.CMU14.RoundStatistics;
using Content.Shared.Tools;
using Robust.Shared.Prototypes;

namespace Content.Server.CMU14.NuclearWar;

[RegisterComponent]
public sealed partial class CMUNuclearWarRuleComponent : Component
{
    [DataField] public bool Crash;
    public EntityUid? CrashShip;
    public TimeSpan CrashNextLarvaCheck;
    public TimeSpan CrashNextIncome;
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

[RegisterComponent]
public sealed partial class CMUNuclearPrinterComponent : Component
{
    [DataField(required: true)] public string Channel = default!;
    private static readonly (ProtoId<ToolQualityPrototype> Quality, string Hint)[] Repairs =
    [
        ("Welding", "cmu-nw-repair-weld"),
        ("Screwing", "cmu-nw-repair-screw"),
        ("Anchoring", "cmu-nw-repair-wrench"),
    ];

    private int _repairStep;
    public bool Broken => _repairStep < Repairs.Length;
    public ProtoId<ToolQualityPrototype> RequiredTool => Repairs[_repairStep].Quality;
    public string RepairHint => Repairs[_repairStep].Hint;

    public bool CompleteRepairStep(int revision)
    {
        if (!Broken || revision != Revision)
            return false;

        _repairStep++;
        Revision++;
        return true;
    }

    public int Completed;
    /// <summary>Stages needed before the disk can print. Admins can change it; a stage's length stays the same.</summary>
    public int Total = NuclearRules.Stages;
    public int Revision;
    public TimeSpan? StageEnd;
    public readonly List<EntityUid> Disks = new();
    public bool Submitted;
    public bool Printed;
    public bool CanRun => !Broken && StageEnd == null && (!Submitted || Completed >= Total);

    public float Progress(TimeSpan now)
    {
        var fraction = StageEnd is { } end
            ? Math.Clamp(1 - (end - now).TotalSeconds / NuclearRules.StageSeconds, 0, 1)
            : 0;
        return (float) ((Completed + fraction) / Total);
    }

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

    /// <summary>Power loss drops the running segment but, unlike a xeno, leaves the repairs intact.</summary>
    public bool AbortStage()
    {
        if (StageEnd == null)
            return false;

        StageEnd = null;
        Revision++;
        return true;
    }

    public void Interrupt()
    {
        StageEnd = null;
        _repairStep = 0;
        Revision++;
    }
}

[RegisterComponent]
public sealed partial class CMUNuclearTargetComponent : Component
{
    public bool Safety = true;
}
