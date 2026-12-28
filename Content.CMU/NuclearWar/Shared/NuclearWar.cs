using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared.CMU14.NuclearWar;

public static class NuclearRules
{
    public const string Preset = "NuclearWar";
    /// <summary>Nuclear War against a hive without players; see Content.CMU/AiNuclearWar.</summary>
    public const string AiPreset = "NuclearWarAI";
    /// <summary>Whether this is Nuclear War, against players or the AI. Crash is not.</summary>
    public static bool IsNuclearWar(string? preset) =>
        string.Equals(preset, Preset, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(preset, AiPreset, StringComparison.OrdinalIgnoreCase);
    public const string CrashPreset = "Crash";
    public const string CrashShipMap = "CMUOmahaCrash";
    public const int CrashArrivalSeconds = 600;
    public const int CrashEvacUnlockSeconds = 900;
    public const int CrashEvacSeconds = 120;
    public const int Stages = 5;
    /// <summary>The most stages an admin can give one printer, which the tactical map can still draw.</summary>
    public const int MaxStages = 10;
    public const int AdminMinuteSeconds = 60;
    public const int StageSeconds = 90;
    public const int FinalSeconds = 480;
    public const int DisruptSeconds = 18;
    /// <summary>Govfor's requisitions budget when the war starts; the printers pay for the rest.</summary>
    public const int StartingFunds = 1000;
    /// <summary>Minutes into the round before the hive can turn a broken communication tower into a pylon.</summary>
    public const int TowerTakeoverMinutes = 30;
    /// <summary>Govfor's requisitions budget when Crash starts. After that only the printers and drills pay.</summary>
    public const int CrashStartingFunds = 1000;
    /// <summary>What finishing a printer stage pays with <see cref="RewardPlayers"/> online; see <see cref="ScaledReward"/>.</summary>
    public const int StageReward = 375;
    public const int FinalStageReward = 1875;
    public const int RewardPlayers = 20;
    /// <summary>A stage reward in proportion to the players online.</summary>
    public static int ScaledReward(int reward, int players) => reward * players / RewardPlayers;
    /// <summary>One slot per <paramref name="perSlot"/> govfor and never less than one; null when that is 0, for no quota.</summary>
    public static int? QuotaSlots(int govfor, int perSlot) => perSlot <= 0 ? null : Math.Max(1, govfor / perSlot);
    /// <summary>Whether so many living govfor call for a Queen: more than <paramref name="needed"/>, or any number when that is 0.</summary>
    public static bool AllowsQueen(int govfor, int needed) => needed <= 0 || govfor > needed;
    /// <summary>Govfor per xeno that larva production aims for when the xeno slots have no ratio of their own.</summary>
    public const int HumansPerXeno = 5;
    /// <summary>What everyone's own bank account holds when they spawn.</summary>
    public const int PersonalStartingFunds = 500;
    /// <summary>What a finished printer stage pays into each living marine's own account.</summary>
    public const int PersonalStageReward = 100;
    public const int DrillIncomeSeconds = 60;
    /// <summary>How often each side hears what it earned.</summary>
    public const int IncomeReportMinutes = 15;
    /// <summary>Xeno slashes that wreck a running drill.</summary>
    public const int DrillSlashes = 6;
    // The detonation: enough total intensity to level everything out to the explosion size limit.
    public const float BlastIntensity = 100_000_000f;
    public const float BlastSlope = 500f;
    public const float BlastMaxTileIntensity = 1000f;
    // Printer order is also the bomb's disk slot order.
    public static readonly string[] Channels = ["Red", "Green", "Blue"];
}

[Serializable, NetSerializable]
public enum CMUNuclearUi : byte
{
    Bomb,
    Printer,
}

[Serializable, NetSerializable]
public sealed class CMUNuclearBombBuiState(bool[] disks, bool anchored, bool safety, TimeSpan? deadline, int finalSeconds = NuclearRules.FinalSeconds)
    : BoundUserInterfaceState
{
    public readonly bool[] Disks = disks;
    public readonly bool Anchored = anchored;
    public readonly bool Safety = safety;
    public readonly TimeSpan? Deadline = deadline;
    public readonly int FinalSeconds = finalSeconds;
}

[Serializable, NetSerializable]
public sealed class CMUNuclearPrinterBuiState(string channel, Color tint, int completed, int total, TimeSpan? stageEnd,
    string status, string action, bool canRun) : BoundUserInterfaceState
{
    public readonly string Channel = channel;
    public readonly Color Tint = tint;
    public readonly int Completed = completed;
    /// <summary>Stages this printer needs; admins can change it.</summary>
    public readonly int Total = total;
    public readonly TimeSpan? StageEnd = stageEnd;
    public readonly string Status = status;
    public readonly string Action = action;
    public readonly bool CanRun = canRun;
}

[Serializable, NetSerializable]
public sealed class CMUNuclearDiskMsg(int slot) : BoundUserInterfaceMessage
{
    public readonly int Slot = slot;
}

[Serializable, NetSerializable]
public sealed class CMUNuclearAnchorMsg : BoundUserInterfaceMessage;

[Serializable, NetSerializable]
public sealed class CMUNuclearSafetyMsg : BoundUserInterfaceMessage;

[Serializable, NetSerializable]
public sealed class CMUNuclearStartMsg : BoundUserInterfaceMessage;

[Serializable, NetSerializable]
public sealed class CMUNuclearRunMsg : BoundUserInterfaceMessage;

/// <summary>Admin-only controls on the bomb and printer panels. The server checks the sender is an admin.</summary>
[Serializable, NetSerializable]
public enum CMUNuclearAdminAction : byte
{
    /// <summary>Bomb: issue every disk not yet issued or inserted.</summary>
    SpawnDisks,
    /// <summary>Bomb: a minute more on the running countdown.</summary>
    AddMinute,
    /// <summary>Bomb: a minute less on the running countdown.</summary>
    RemoveMinute,
    /// <summary>Printer: finish the current stage now, reward included.</summary>
    CompleteStage,
    /// <summary>Printer: one stage fewer in total.</summary>
    RemoveStage,
    /// <summary>Printer: one stage more in total.</summary>
    AddStage,
}

[Serializable, NetSerializable]
public sealed class CMUNuclearAdminMsg(CMUNuclearAdminAction action) : BoundUserInterfaceMessage
{
    public readonly CMUNuclearAdminAction Action = action;
}

[RegisterComponent]
public sealed partial class CMUNuclearPrinterSpawnPointComponent : Component;

/// <summary>A mining drill spawns here when the printers do, an advanced one under a cave roof.</summary>
[RegisterComponent]
public sealed partial class CMUNuclearDrillSpawnPointComponent : Component;

[Serializable, NetSerializable]
public enum CMUNuclearDrillVisuals : byte
{
    Running,
}

[RegisterComponent]
public sealed partial class CMUNuclearMarkerComponent : Component
{
    [DataField] public Color Tint = Color.White;
}

[Serializable, NetSerializable]
public sealed partial class NuclearWorkEvent : DoAfterEvent
{
    [DataField] public int Revision;
    public override DoAfterEvent Clone() => new NuclearWorkEvent { Revision = Revision };
}

[Serializable, NetSerializable]
public sealed class NuclearStatusEvent(string[] rows, int seconds, bool flash) : EntityEventArgs
{
    public readonly Dictionary<Color, float> PrintProgress = new();
    /// <summary>Each printer's stage count, by tint, for drawing its progress boxes.</summary>
    public readonly Dictionary<Color, int> PrintStages = new();
    public readonly HashSet<Color> ActivePrinters = new();
    public readonly string[] Rows = rows;
    public readonly int Seconds = seconds;
    public readonly bool Flash = flash;
    public int CollapseSeconds;
}
