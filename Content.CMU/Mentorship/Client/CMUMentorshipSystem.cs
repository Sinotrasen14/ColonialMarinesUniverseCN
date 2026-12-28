using Content.Shared.CMU14.Mentorship;

namespace Content.Client.CMU14.Mentorship;

/// <summary>Knows what this player is signed up as.</summary>
public sealed partial class CMUMentorshipSystem : EntitySystem
{
    public event Action? Updated;

    public CMUMentorRole Role { get; private set; }

    /// <summary>What the player teaches as a mentor.</summary>
    public CMUApprenticeTypes Types { get; private set; }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<CMUMentorStateEvent>(OnState);
    }

    private void OnState(CMUMentorStateEvent ev)
    {
        Role = ev.Role;
        Types = ev.Types;
        Updated?.Invoke();
    }

    public void SignUp(CMUMentorRole role, CMUApprenticeTypes types = CMUApprenticeTypes.None) =>
        RaiseNetworkEvent(new CMUMentorSignUpRequest(role, types));
}
