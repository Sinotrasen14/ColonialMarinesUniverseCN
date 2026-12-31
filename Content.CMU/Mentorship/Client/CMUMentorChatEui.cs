using System.Linq;
using System.Numerics;
using Content.Client.Eui;
using Content.Shared.CCVar;
using Content.Shared.CMU14.Mentorship;
using Content.Shared.Eui;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Configuration;
using Robust.Shared.Utility;

namespace Content.Client.CMU14.Mentorship;

[UsedImplicitly]
public sealed class CMUMentorChatEui : BaseEui
{
    private CMUMentorChatWindow? _window;

    public override void Opened()
    {
        _window = new CMUMentorChatWindow();
        _window.OnClose += OnWindowClosed;
        _window.OnSend += OnSend;
        _window.OpenCentered();
    }

    public override void HandleState(EuiStateBase state)
    {
        if (state is CMUMentorChatEuiState chat)
            _window?.UpdateState(chat);
    }

    public override void Closed()
    {
        if (_window == null)
            return;

        _window.OnClose -= OnWindowClosed;
        _window.OnSend -= OnSend;
        _window.Close();
        _window = null;
    }

    private void OnWindowClosed() => SendMessage(new CloseEuiMessage());
    private void OnSend(string text) => SendMessage(new CMUMentorChatSendMsg(text));
}

public sealed class CMUMentorChatWindow : DefaultWindow
{
    private static readonly Color OwnColor = Color.FromHex("#8FC7FF");
    private static readonly Color PartnerColor = Color.FromHex("#F0C448");

    public event Action<string>? OnSend;

    private readonly Label _note = new() { StyleClasses = { "LabelSubText" } };
    private readonly OutputPanel _messages = new() { HorizontalExpand = true, VerticalExpand = true };
    private readonly LineEdit _input = new() { HorizontalExpand = true, PlaceHolder = Loc.GetString("cmu-mentor-chat-placeholder") };
    private readonly Button _send = new() { Text = Loc.GetString("cmu-mentor-chat-send") };
    private List<CMUMentorChatLine>? _lines;

    public CMUMentorChatWindow()
    {
        Title = Loc.GetString("cmu-mentor-chat-title");
        MinSize = new Vector2(320, 240);
        SetSize = new Vector2(460, 380);

        var limit = IoCManager.Resolve<IConfigurationManager>().GetCVar(CCVars.ChatMaxMessageLength);
        _input.IsValid = text => text.Length <= limit;
        _input.OnTextEntered += _ => Send();
        _send.OnPressed += _ => Send();
        SetCanSend(false);

        Contents.AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 6,
            Margin = new Thickness(8),
            Children =
            {
                _note,
                _messages,
                new BoxContainer
                {
                    Orientation = BoxContainer.LayoutOrientation.Horizontal,
                    SeparationOverride = 4,
                    Children = { _input, _send },
                },
            },
        });
    }

    private void Send()
    {
        if (!_input.Editable || string.IsNullOrWhiteSpace(_input.Text))
            return;

        OnSend?.Invoke(_input.Text);
        _input.Clear();
        _input.GrabKeyboardFocus();
    }

    private void SetCanSend(bool canSend)
    {
        _input.Editable = canSend;
        _send.Disabled = !canSend;
        _note.Text = Loc.GetString(canSend ? "cmu-mentor-chat-note" : "cmu-mentor-chat-no-body");
    }

    public void UpdateState(CMUMentorChatEuiState state)
    {
        Title = Loc.GetString("cmu-mentor-chat-title-with", ("name", state.Partner));
        SetCanSend(state.CanSend);
        if (_lines != null && _lines.SequenceEqual(state.Lines))
            return;

        _lines = state.Lines;
        _messages.Clear();
        foreach (var line in _lines)
        {
            // Added as plain text, so that players can't use markup.
            var message = new FormattedMessage();
            message.PushColor(line.Own ? OwnColor : PartnerColor);
            message.AddText(Loc.GetString("cmu-mentor-chat-name", ("name", line.Name)));
            message.Pop();
            message.AddText(line.Text);
            _messages.AddMessage(message);
        }

        _messages.ScrollToBottom();
    }
}
