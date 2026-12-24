using Content.Shared.Roles;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Xenonids.ManageHive.Boons;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(HiveBoonSystem))]
public sealed partial class HiveKingCocoonComponent : Component
{
    [DataField, AutoNetworkedField]
    public TimeSpan TimeLeft = TimeSpan.FromMinutes(10);

    [DataField, AutoNetworkedField]
    public int LastPylons;

    [DataField, AutoNetworkedField]
    public int RequiredPylons = 2;

    [DataField, AutoNetworkedField]
    public bool FirstWarning;

    [DataField, AutoNetworkedField]
    public bool VoteStarted;

    [DataField, AutoNetworkedField]
    public bool FinalWarning;

    [DataField, AutoNetworkedField]
    public EntProtoId Spawn = "RMCXenoKing";

    [DataField]
    public bool AnyoneCanBeKing;

    // CMU14: other cocoons (the Nuclear War crusher) reuse the countdown, vote and hatching with their own text.
    /// <summary>Prefix of the paused, resumed, minutes, seconds, hatch and stopped announcements.</summary>
    [DataField]
    public string AnnouncementPrefix = "rmc-boon-king-announcement";

    [DataField]
    public LocId VoteTitle = "cmu-king-vote-title";

    [DataField]
    public LocId VoteDescription = "cmu-king-vote-description";

    /// <summary>With too few living marines on the planet, skip straight to the vote.</summary>
    [DataField]
    public bool HurryWithFewMarines = true;
}
