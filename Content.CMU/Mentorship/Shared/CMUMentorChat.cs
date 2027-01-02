using Content.Shared.Actions;
using Content.Shared.Eui;
using Robust.Shared.Serialization;

namespace Content.Shared.CMU14.Mentorship;

/// <summary>Opens or closes the out of character chat with the other one of the pair.</summary>
public sealed partial class CMUMentorChatActionEvent : InstantActionEvent;

/// <param name="Own">Whether the player looking at it wrote it.</param>
[Serializable, NetSerializable]
public readonly record struct CMUMentorChatLine(string Name, string Text, bool Own);

/// <param name="canSend">False while the player has no body, as a ghost or in the lobby.</param>
[Serializable, NetSerializable]
public sealed class CMUMentorChatEuiState(string partner, List<CMUMentorChatLine> lines, bool canSend) : EuiStateBase
{
    public readonly string Partner = partner;
    public readonly List<CMUMentorChatLine> Lines = lines;
    public readonly bool CanSend = canSend;
}

[Serializable, NetSerializable]
public sealed class CMUMentorChatSendMsg(string text) : EuiMessageBase
{
    public readonly string Text = text;
}
