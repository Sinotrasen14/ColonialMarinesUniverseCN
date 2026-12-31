using Content.Server.EUI;
using Content.Shared.CMU14.Mentorship;
using Content.Shared.Eui;

namespace Content.Server.CMU14.Mentorship;

/// <summary>One player's window onto the chat of their pair.</summary>
public sealed class CMUMentorChatEui(CMUMentorshipSystem mentorship) : BaseEui
{
    public override void Opened() => StateDirty();

    public override void Closed() => mentorship.OnChatClosed(this);

    public override EuiStateBase GetNewState() => mentorship.GetChatState(Player);

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);
        if (msg is CMUMentorChatSendMsg send)
            mentorship.SendChat(Player, send.Text);
    }
}
