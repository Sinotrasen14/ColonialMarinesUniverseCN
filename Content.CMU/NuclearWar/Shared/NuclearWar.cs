using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared.CMU14.NuclearWar;

public static class NuclearRules
{
    public const string Preset = "NuclearWar";
    public const int Stages = 5;
    public const int StageSeconds = 90;
    public const int FinalSeconds = 600;
    public const int DisruptSeconds = 5;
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
public sealed class CMUNuclearBombBuiState(bool[] disks, bool anchored, bool safety, TimeSpan? deadline)
    : BoundUserInterfaceState
{
    public readonly bool[] Disks = disks;
    public readonly bool Anchored = anchored;
    public readonly bool Safety = safety;
    public readonly TimeSpan? Deadline = deadline;
}

[Serializable, NetSerializable]
public sealed class CMUNuclearPrinterBuiState(string channel, Color tint, int completed, TimeSpan? stageEnd,
    string status, string action, bool canRun) : BoundUserInterfaceState
{
    public readonly string Channel = channel;
    public readonly Color Tint = tint;
    public readonly int Completed = completed;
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

[RegisterComponent]
public sealed partial class CMUNuclearPrinterSpawnPointComponent : Component;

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
    public readonly HashSet<Color> ActivePrinters = new();
    public readonly string[] Rows = rows;
    public readonly int Seconds = seconds;
    public readonly bool Flash = flash;
    public int CollapseSeconds;
}
