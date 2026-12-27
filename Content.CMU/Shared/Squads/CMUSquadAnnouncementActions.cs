using Content.Shared.Actions;
using Content.Shared._RMC14.Dialog;
using Robust.Shared.Serialization;

namespace Content.Shared.CMU14.Squads;

public sealed partial class CMUSquadAnnouncementActionEvent : InstantActionEvent;

[Serializable, NetSerializable]
public sealed record CMUSquadAnnouncementInputEvent(NetEntity Actor, string Message = "") : DialogInputEvent(Message);
