using Content.Shared.Actions;
using Robust.Shared.Network;
using Robust.Shared.Serialization;

namespace Content.Shared.CMU14.Mentorship;

/// <summary>One of a pair asks the other to end it.</summary>
public sealed partial class CMUMentorUnbindActionEvent : InstantActionEvent;

/// <summary>The other's answer. Closing the dialog or letting it run out is a no.</summary>
[Serializable, NetSerializable]
public sealed record CMUMentorUnbindAnswerEvent(NetUserId Requester, bool Agreed);
