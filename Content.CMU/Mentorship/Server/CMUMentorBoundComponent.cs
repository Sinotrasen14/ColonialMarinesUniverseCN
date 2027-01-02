namespace Content.Server.CMU14.Mentorship;

/// <summary>On the body of a player who is paired with a mentor or an apprentice.</summary>
[RegisterComponent, Access(typeof(CMUMentorshipSystem))]
public sealed partial class CMUMentorBoundComponent : Component
{
    [DataField]
    public EntityUid? Action;

    [DataField]
    public EntityUid? ChatAction;
}
