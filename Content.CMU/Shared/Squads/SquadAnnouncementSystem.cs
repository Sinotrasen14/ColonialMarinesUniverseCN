using Content.Shared._RMC14.Dialog;
using Content.Shared._RMC14.Marines.Announce;
using Content.Shared._RMC14.Marines.Squads;
using Content.Shared.CMU14.Announce.Overlay;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared.CMU14.Squads;

/// <summary>
/// Gives squad leaders a skill action that sends a text announcement only to their own squad.
/// The card uses the squad's name as its title and the squad's colour as its accent.
/// </summary>
public sealed partial class SquadAnnouncementSystem : EntitySystem
{
    [Dependency] private DialogSystem _dialog = default!;
    [Dependency] private SharedMarineAnnounceSystem _marineAnnounce = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    private static readonly EntProtoId<CMUAnnouncementPresetComponent> AnnouncementPreset = "CMUAnnouncementSquadLeader";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<SquadLeaderComponent, CMUSquadAnnouncementActionEvent>(OnAnnouncementAction);
        SubscribeLocalEvent<SquadLeaderComponent, CMUSquadAnnouncementInputEvent>(OnAnnouncementInput);
    }

    private void OnAnnouncementAction(Entity<SquadLeaderComponent> ent, ref CMUSquadAnnouncementActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;

        if (!TryGetSquad(ent.Owner, out var squad, out _, out var squadName))
        {
            _popup.PopupEntity(Loc.GetString("cmu-squad-announcement-no-squad"), ent.Owner, ent.Owner, PopupType.SmallCaution);
            return;
        }

        if (!_mobState.IsAlive(ent.Owner))
        {
            _popup.PopupEntity(Loc.GetString("cmu-squad-announcement-not-alive"), ent.Owner, ent.Owner, PopupType.SmallCaution);
            return;
        }

        _dialog.OpenInput(
            ent.Owner,
            Loc.GetString("cmu-squad-announcement-prompt", ("squad", squadName)),
            new CMUSquadAnnouncementInputEvent(GetNetEntity(ent.Owner)),
            largeInput: true,
            characterLimit: 200,
            minCharacterLimit: 1,
            smartCheck: true,
            title: Loc.GetString("cmu-squad-announcement-dialog-title", ("squad", squadName)));
    }

    private void OnAnnouncementInput(Entity<SquadLeaderComponent> ent, ref CMUSquadAnnouncementInputEvent args)
    {
        if (!TryGetEntity(args.Actor, out var actor) || actor != ent.Owner)
            return;

        var message = args.Message.Trim();
        if (message.Length == 0)
            return;

        if (!_mobState.IsAlive(ent.Owner))
            return;

        if (!TryGetSquad(ent.Owner, out var squad, out var team, out var squadName))
            return;

        var escapedMessage = FormattedMessage.EscapeText(message);
        var chatMessage = Loc.GetString(
            "cmu-squad-announcement-chat",
            ("color", team.Color.ToHex()),
            ("squad", FormattedMessage.EscapeText(squadName)),
            ("message", escapedMessage));

        var overlay = new CMUAnnouncementOverlay(
            AnnouncementPreset,
            escapedMessage,
            Speaker: ent.Owner,
            Title: squadName,
            Accent: team.Color);

        // The shared announcer filters the chat, sound and overlay to members of this exact squad.
        _marineAnnounce.AnnounceSquad(chatMessage, squad, sound: null, overlay: overlay);
    }

    private bool TryGetSquad(EntityUid leader, out EntityUid squad, out SquadTeamComponent team, out string squadName)
    {
        squad = default;
        team = default!;
        squadName = string.Empty;

        if (!TryComp<SquadMemberComponent>(leader, out var member) ||
            member.Squad is not { } squadUid ||
            !TryComp(squadUid, out SquadTeamComponent? teamComp))
        {
            return false;
        }

        squad = squadUid;
        team = teamComp;
        squadName = Name(squadUid);
        return true;
    }
}
