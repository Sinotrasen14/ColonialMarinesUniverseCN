using Content.Shared._RMC14.Xenonids.Parasite;
using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared.CMU14.Xenomorphs.Parasite;

/// <summary>
///     While this game rule is active, a parasite infects its host after a short fixed hold, and until then anyone
///     else can pull it off through the strip menu.
/// </summary>
[RegisterComponent]
[Access(typeof(SharedXenoParasiteSystem))]
public sealed partial class CMUHuggerStripRuleComponent : Component
{
    [DataField]
    public TimeSpan HoldTime = TimeSpan.FromSeconds(25);

    [DataField]
    public TimeSpan StripDelay = TimeSpan.FromSeconds(5);
}

/// <summary>Raised on someone when an item they wear is picked in their strip menu. Handling it replaces the usual removal.</summary>
[ByRefEvent]
public record struct CMUStripSlotAttemptEvent(EntityUid User, EntityUid Item, bool Handled = false);

[Serializable, NetSerializable]
public sealed partial class CMUStripParasiteDoAfterEvent : SimpleDoAfterEvent;
