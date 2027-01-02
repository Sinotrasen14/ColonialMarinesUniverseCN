using System.Linq;
using Content.Shared._RMC14.Areas;
using Content.Shared._RMC14.Dialog;
using Content.Shared._RMC14.Tracker;
using Content.Shared.Actions;
using Content.Shared.Alert;
using Content.Shared.CMU14.Mentorship;
using Content.Shared.CMU14.ZLevels.Core.EntitySystems;
using Content.Shared.Mobs.Components;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server.CMU14.Mentorship;

/// <summary>What a pair gets: a dialog about each other, a tracker, a chat, and an action to part if both agree.</summary>
public sealed partial class CMUMentorshipSystem
{
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private AreaSystem _areas = default!;
    [Dependency] private DialogSystem _dialog = default!;
    [Dependency] private TrackerSystem _tracker = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private CMUSharedZLevelsSystem _zLevels = default!;

    private static readonly ProtoId<AlertPrototype> TrackerAlert = "CMUMentorTracker";
    private static readonly EntProtoId UnbindAction = "CMUActionMentorUnbind";
    private static readonly TimeSpan DialogTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan TrackEvery = TimeSpan.FromSeconds(1);

    /// <summary>The last body each paired player had; it is still tracked while they are a ghost.</summary>
    private readonly Dictionary<NetUserId, EntityUid> _bodies = new();
    private TimeSpan _nextTrack;

    private void InitializeBound()
    {
        SubscribeLocalEvent<CMUMentorBoundComponent, CMUMentorUnbindActionEvent>(OnUnbindAction);
        SubscribeLocalEvent<ActorComponent, CMUMentorUnbindAnswerEvent>(OnUnbindAnswer);
    }

    private void UpdateBound(TimeSpan now)
    {
        if (_bindings.Count == 0 || now < _nextTrack)
            return;

        _nextTrack = now + TrackEvery;
        foreach (var binding in _bindings.ToArray())
        {
            // Never show a player where someone on the other side is.
            if (ChangedSide(binding))
            {
                Unbind(binding);
                continue;
            }

            var mentor = UpdateBody(binding.Mentor);
            var apprentice = UpdateBody(binding.Apprentice);
            PointAt(mentor, apprentice);
            PointAt(apprentice, mentor);
        }
    }

    /// <summary>Moves the action and tracker along when the player changes bodies.</summary>
    private EntityUid? UpdateBody(NetUserId user)
    {
        EntityUid? body = _bodies.TryGetValue(user, out var known) && !TerminatingOrDeleted(known) ? known : null;
        if (!_players.TryGetSessionById(user, out var session) || session.AttachedEntity is not { } current ||
            current == body || !HasComp<MobStateComponent>(current))
            return body;

        ClearBody(user);
        _bodies[user] = current;
        var bound = EnsureComp<CMUMentorBoundComponent>(current);
        bound.ChatAction = _actions.AddAction(current, ChatAction);
        bound.Action = _actions.AddAction(current, UnbindAction);
        return current;
    }

    private void ClearBody(NetUserId user)
    {
        if (!_bodies.Remove(user, out var body) || TerminatingOrDeleted(body) ||
            !TryComp(body, out CMUMentorBoundComponent? bound))
            return;

        _actions.RemoveAction(body, bound.Action);
        _actions.RemoveAction(body, bound.ChatAction);
        _alerts.ClearAlert(body, TrackerAlert);
        RemComp<CMUMentorBoundComponent>(body);
    }

    private void PointAt(EntityUid? body, EntityUid? target)
    {
        if (body is not { } from)
            return;

        // Off, unless the other is on the same map or a floor above or below.
        short severity = 0;
        if (target is { } to)
        {
            var coordinates = _transform.GetMapCoordinates(to);
            if (_zLevels.IsSameZNetwork(Transform(from).MapID, coordinates.MapId))
                severity = _tracker.GetAlertSeverity(from, coordinates);
        }

        _alerts.ShowAlert(from, TrackerAlert, severity);
    }

    private void TellBound(NetUserId user, NetUserId partner, string message, string type)
    {
        var area = _players.TryGetSessionById(partner, out var other) && other.AttachedEntity is { } mob
            ? _areas.GetAreaName(mob)
            : Loc.GetString("rmc-tacmap-alert-no-area");
        var text = Loc.GetString(message, ("name", BodyName(partner)), ("type", type), ("area", area)) +
                   "\n" + Loc.GetString("cmu-mentor-chat-hint");

        if (!_players.TryGetSessionById(user, out var session))
            return;

        _chat.DispatchServerMessage(session, text);
        if (session.AttachedEntity is { } body && !HasComp<DialogComponent>(body))
        {
            _dialog.OpenOptions(body, Loc.GetString("cmu-mentor-dialog-title"),
                [new DialogOption(Loc.GetString("cmu-mentor-dialog-ok"))], text, timeout: DialogTimeout);
        }
    }

    private void OnUnbindAction(Entity<CMUMentorBoundComponent> ent, ref CMUMentorUnbindActionEvent args)
    {
        if (args.Handled || !TryComp(ent, out ActorComponent? actor))
            return;

        var user = actor.PlayerSession.UserId;
        if (!TryGetBinding(user, out var binding))
            return;

        args.Handled = true;
        var partner = Partner(binding, user);
        if (!_players.TryGetSessionById(partner, out var session) || session.Status == SessionStatus.Disconnected ||
            IsBodyDead(partner))
        {
            // Nobody is left to agree: they left, or they died.
            Separate(binding);
            return;
        }

        if (session.AttachedEntity is not { } body || HasComp<DialogComponent>(body))
        {
            Tell(user, "cmu-mentor-unbind-busy");
            return;
        }

        var refuse = new CMUMentorUnbindAnswerEvent(user, false);
        _dialog.OpenOptions(body, Loc.GetString("cmu-mentor-dialog-title"),
            [
                new DialogOption(Loc.GetString("cmu-mentor-unbind-agree"), new CMUMentorUnbindAnswerEvent(user, true)),
                new DialogOption(Loc.GetString("cmu-mentor-unbind-refuse"), refuse),
            ],
            Loc.GetString("cmu-mentor-unbind-request", ("name", Name(ent))), refuse, DialogTimeout);
        Tell(user, "cmu-mentor-unbind-sent");
    }

    private void OnUnbindAnswer(Entity<ActorComponent> ent, ref CMUMentorUnbindAnswerEvent args)
    {
        // They may have been unpaired, or paired with someone else, since the request.
        var user = ent.Comp.PlayerSession.UserId;
        if (!TryGetBinding(user, out var binding) || Partner(binding, user) != args.Requester)
            return;

        if (args.Agreed)
            Separate(binding);
        else
            Tell(args.Requester, "cmu-mentor-unbind-refused");
    }

    /// <summary>Whether the player's last body is dead or gone, even if they are a ghost now.</summary>
    private bool IsBodyDead(NetUserId user) =>
        _bodies.TryGetValue(user, out var body) && (TerminatingOrDeleted(body) || _mobState.IsDead(body));

    private static NetUserId Partner(CMUMentorBinding binding, NetUserId user) =>
        binding.Mentor == user ? binding.Apprentice : binding.Mentor;

    /// <summary>Breaks up a pair for the rest of the round.</summary>
    private void Separate(CMUMentorBinding binding)
    {
        _separated.Add((binding.Mentor, binding.Apprentice));
        Unbind(binding);
    }
}
