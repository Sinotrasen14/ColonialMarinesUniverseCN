using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared.CMU14.Ship.Serica;

public enum SericaDeviceKind : byte
{
    Brig, Containment, Flash, Shutdown, Oxygen, Cryo, Gel, Biomass,
    Extractor, Collector, Toner, Gibber, Checkout, Facepaint,
}

public enum SericaDoorPart : byte
{
    Door, Window, Shutter, Lockdown,
}

[RegisterComponent]
public sealed partial class CMUSericaWallCabinetComponent : Component;

[RegisterComponent]
public sealed partial class CMUSericaDeviceComponent : Component
{
    [DataField(required: true)] public SericaDeviceKind Kind;
    [DataField] public string Circuit = string.Empty;
    [DataField] public bool Permanent;

    public bool Operating;
    public bool Automatic = true;
    public TimeSpan Deadline;
    public TimeSpan Remaining;
    public TimeSpan Duration;
    public TimeSpan NextTick;
    public TimeSpan Cooldown;
    public EntityUid? Merchant;
    public EntityUid? Operator;
    public int Price;
    public int Biomass;
    public int TanksPrinted;
    public int SplintsPrinted;
    public Queue<SericaCommand> Queue = new();
    public int Temperature = 293;
    public string Report = string.Empty;
    public bool Disabled;
    public bool ProcessingOrgan;
}

[RegisterComponent]
public sealed partial class CMUSericaInterlockComponent : Component
{
    [DataField(required: true)] public string Circuit = string.Empty;
    [DataField] public SericaDoorPart Part;
    public bool Locked;
}

[RegisterComponent]
public sealed partial class CMUSericaTurnstileComponent : Component;

[RegisterComponent]
public sealed partial class CMUSericaTrackerComponent : Component
{
    public string? Faction;
}

[RegisterComponent]
public sealed partial class CMUSericaTaggedComponent : Component
{
    public string Faction = string.Empty;
    public bool Added;
}

[RegisterComponent]
public sealed partial class CMUSericaFacepaintComponent : Component;

[RegisterComponent]
public sealed partial class CMUSericaEmptyGelComponent : Component;

[Serializable, NetSerializable]
public enum CMUSericaDeviceUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public enum SericaCommand : byte
{
    Start, Pause, Reset, Release, Door, Flash, Window, Shutter, Auto,
    Eject, Tank, Process, Laser, Incision, Incinerator, Extractor, Price, Cancel,
    Grinder, Sleeper, Splints,
}

[Serializable, NetSerializable]
public sealed class CMUSericaDeviceMessage(SericaCommand command, int number, string note) : BoundUserInterfaceMessage
{
    public readonly SericaCommand Command = command;
    public readonly int Number = number;
    public readonly string Note = note;
}

[Serializable, NetSerializable]
public sealed class CMUSericaDeviceState(
    string title,
    string status,
    SericaCommand[] commands,
    string? field,
    int value,
    bool report) : BoundUserInterfaceState
{
    public readonly string Title = title;
    public readonly string Status = status;
    public readonly SericaCommand[] Commands = commands;
    public readonly string? Field = field;
    public readonly int Value = value;
    public readonly bool Report = report;
}

[Serializable, NetSerializable]
public sealed partial class CMUSericaInsertEvent : SimpleDoAfterEvent
{
    [DataField] public NetEntity Patient;

    public CMUSericaInsertEvent(NetEntity patient)
    {
        Patient = patient;
    }
}

[Serializable, NetSerializable]
public enum CMUSericaDeviceVisuals : byte
{
    State,
}

[Serializable, NetSerializable]
public sealed partial class CMUSericaDeployEvent : SimpleDoAfterEvent;

[RegisterComponent]
public sealed partial class CMUSericaEvidenceBagComponent : Component;

[RegisterComponent]
public sealed partial class CMUSericaCodesComponent : Component;

[RegisterComponent]
public sealed partial class CMUSericaPrintsComponent : Component
{
    public TimeSpan VisibleUntil;
}

[Serializable, NetSerializable]
public sealed partial class CMUSericaTagEvent : SimpleDoAfterEvent;

[RegisterComponent]
public sealed partial class CMUSericaUpgradeDiskComponent : Component
{
    [DataField] public bool Grinder;
}

[RegisterComponent]
public sealed partial class CMUSericaUpgradeSlotComponent : Component
{
    public bool Upgraded;
}
