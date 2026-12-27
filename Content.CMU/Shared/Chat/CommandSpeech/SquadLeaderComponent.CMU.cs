using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Marines.Squads;

// CMU14: RMC-14/RMC-14#10523, squad leaders toggle their command speech with an action.
public sealed partial class SquadLeaderComponent
{
    [DataField]
    public EntProtoId CommandSpeechActionId = "CMUActionCommandSpeechToggle";

    [DataField]
    public EntityUid? CommandSpeechAction;

    [DataField, AutoNetworkedField]
    public bool CommandSpeechActive;

    // CMU14: squad-only announcement action.
    [DataField]
    public EntProtoId SquadAnnouncementActionId = "CMUActionSquadAnnouncement";

    [DataField]
    public EntityUid? SquadAnnouncementAction;
}
