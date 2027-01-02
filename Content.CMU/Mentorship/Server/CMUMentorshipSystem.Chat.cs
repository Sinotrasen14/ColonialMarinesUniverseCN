using System.Linq;
using Content.Server._RMC14.Admin;
using Content.Server.EUI;
using Content.Shared.CCVar;
using Content.Shared.CMU14.Mentorship;
using Content.Shared.Database;
using Content.Shared.Mobs.Components;
using Content.Shared.Players.RateLimiting;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server.CMU14.Mentorship;

/// <summary>An out of character chat only the pair can see, opened with an action. Admins find it in the logs.</summary>
public sealed partial class CMUMentorshipSystem
{
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private RMCChatBansManager _chatBans = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private EuiManager _eui = default!;

    private static readonly EntProtoId ChatAction = "CMUActionMentorChat";
    private static readonly SoundSpecifier ChatSound = new SoundPathSpecifier("/Audio/_RMC14/Effects/Admin/mhelp.ogg");
    private const int MaxChatLines = 50;

    private readonly Dictionary<CMUMentorBinding, List<(NetUserId User, string Name, string Text)>> _chatLines = new();
    private readonly Dictionary<NetUserId, CMUMentorChatEui> _chatWindows = new();

    private void InitializeChat()
    {
        SubscribeLocalEvent<CMUMentorBoundComponent, CMUMentorChatActionEvent>(OnChatAction);
    }

    private void OnChatAction(Entity<CMUMentorBoundComponent> ent, ref CMUMentorChatActionEvent args)
    {
        if (args.Handled || !TryComp(ent, out ActorComponent? actor))
            return;

        var user = actor.PlayerSession.UserId;
        if (!TryGetBinding(user, out _))
            return;

        args.Handled = true;
        if (_chatWindows.TryGetValue(user, out var open))
        {
            open.Close();
            return;
        }

        var window = new CMUMentorChatEui(this);
        _chatWindows.Add(user, window);
        _eui.OpenEui(window, actor.PlayerSession);
    }

    public void OnChatClosed(CMUMentorChatEui window) => _chatWindows.Remove(window.Player.UserId);

    public CMUMentorChatEuiState GetChatState(ICommonSession player)
    {
        if (!TryGetBinding(player.UserId, out var binding))
            return new CMUMentorChatEuiState(string.Empty, new List<CMUMentorChatLine>(), false);

        var lines = _chatLines.TryGetValue(binding, out var said)
            ? said.Select(l => new CMUMentorChatLine(l.Name, l.Text, l.User == player.UserId)).ToList()
            : new List<CMUMentorChatLine>();
        return new CMUMentorChatEuiState(BodyName(Partner(binding, player.UserId)), lines, CanChat(player));
    }

    public void SendChat(ICommonSession player, string text)
    {
        text = text.Trim();
        if (text.Length == 0 || !TryGetBinding(player.UserId, out var binding) || !CanChat(player) ||
            _chat.HandleRateLimit(player) != RateLimitStatus.Allowed)
            return;

        var limit = _config.GetCVar(CCVars.ChatMaxMessageLength);
        if (text.Length > limit)
        {
            Tell(player.UserId, "chat-manager-max-message-length-exceeded-message", ("limit", limit));
            return;
        }

        if (_chatBans.IsChatBanned(player.UserId, ChatType.Ooc))
        {
            Tell(player.UserId, "rmc-chat-bans-banned");
            return;
        }

        var name = BodyName(player.UserId);
        var lines = _chatLines.GetOrNew(binding);
        lines.Add((player.UserId, name, text));
        if (lines.Count > MaxChatLines)
            lines.RemoveAt(0);

        var partner = Partner(binding, player.UserId);
        _adminLog.Add(LogType.Chat, LogImpact.Low,
            $"Mentor chat from {player:Player} to {BodyName(partner)}: {text}");

        RefreshChat(player.UserId);
        RefreshChat(partner);
        if (_chatWindows.ContainsKey(partner) || !_players.TryGetSessionById(partner, out var other))
            return;

        // Their window is closed, so put it in their chat box.
        _audio.PlayGlobal(ChatSound, other);
        _chat.DispatchServerMessage(other,
            Loc.GetString("cmu-mentor-chat-received", ("name", name), ("text", text)), suppressLog: true);
    }

    /// <summary>Ghosts see too much of the round to pass it on. The dead who stay in their body may talk.</summary>
    private bool CanChat(ICommonSession player) =>
        player.AttachedEntity is { } body && HasComp<MobStateComponent>(body);

    private void RefreshChat(NetUserId user)
    {
        if (_chatWindows.TryGetValue(user, out var window))
            window.StateDirty();
    }

    private void EndChat(CMUMentorBinding binding)
    {
        _chatLines.Remove(binding);
        CloseChat(binding.Mentor);
        CloseChat(binding.Apprentice);
    }

    private void CloseChat(NetUserId user)
    {
        if (_chatWindows.TryGetValue(user, out var window))
            window.Close();
    }

    private void ClearChats()
    {
        _chatLines.Clear();
        foreach (var user in _chatWindows.Keys.ToArray())
        {
            CloseChat(user);
        }
    }
}
