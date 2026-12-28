using Robust.Shared;
using Robust.Shared.Configuration;
using Robust.Shared.Serialization;

namespace Content.Shared.CMU14.Eord;

[CVarDefs]
public sealed partial class CMUEordCCVars : CVars
{
    /// <summary>Whether ghosts may join the deathmatch, during the round or after it. Read continuously, so it applies at once.</summary>
    public static readonly CVarDef<bool> Enabled =
        CVarDef.Create("cmu.eord_enabled", false, CVar.SERVERONLY);
}

/// <summary>Tells a client whether to offer the deathmatch to ghosts.</summary>
[Serializable, NetSerializable]
public sealed class CMUEordStatusEvent(bool open) : EntityEventArgs
{
    public readonly bool Open = open;
}

/// <summary>A ghost asks to join the deathmatch.</summary>
[Serializable, NetSerializable]
public sealed class CMUEordJoinRequest : EntityEventArgs;
