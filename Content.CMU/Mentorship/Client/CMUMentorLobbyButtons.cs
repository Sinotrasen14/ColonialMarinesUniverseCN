using Content.Shared.CMU14.Mentorship;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.CMU14.Mentorship;

/// <summary>The lobby's buttons to become a mentor or an apprentice; pressing the apprentice button again signs off.</summary>
public sealed partial class CMUMentorLobbyButtons : BoxContainer
{
    [Dependency] private IEntityManager _entities = default!;

    private readonly Button _mentor = new() { HorizontalExpand = true, MinHeight = 28 };
    private readonly Button _apprentice = new() { HorizontalExpand = true, MinHeight = 28 };
    private CMUMentorshipSystem? _system;
    private CMUMentorWindow? _window;

    public CMUMentorLobbyButtons()
    {
        IoCManager.InjectDependencies(this);
        Orientation = LayoutOrientation.Horizontal;
        SeparationOverride = 5;
        HorizontalExpand = true;
        _mentor.ToolTip = Loc.GetString("cmu-mentor-tooltip-mentor");
        _apprentice.ToolTip = Loc.GetString("cmu-mentor-tooltip-apprentice");
        _mentor.OnPressed += _ => OpenWindow();
        _apprentice.OnPressed += _ => _system?.SignUp(_system.Role == CMUMentorRole.Apprentice
            ? CMUMentorRole.None
            : CMUMentorRole.Apprentice);
        AddChild(_mentor);
        AddChild(_apprentice);
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _system = _entities.System<CMUMentorshipSystem>();
        _system.Updated += Refresh;
        Refresh();
    }

    protected override void ExitedTree()
    {
        // Entity systems may already be unregistered when the lobby leaves the tree.
        if (_system != null)
            _system.Updated -= Refresh;
        _system = null;
        _window?.Close();
        base.ExitedTree();
    }

    private void OpenWindow()
    {
        if (_system is not { } system)
            return;

        _window?.Close();
        var window = new CMUMentorWindow(system.Role == CMUMentorRole.Mentor ? system.Types : CMUApprenticeTypes.None);
        window.OnConfirm += types =>
            system.SignUp(types == CMUApprenticeTypes.None ? CMUMentorRole.None : CMUMentorRole.Mentor, types);
        window.OnClose += () => _window = null;
        window.OpenCentered();
        _window = window;
    }

    private void Refresh()
    {
        var role = _system?.Role ?? CMUMentorRole.None;
        _mentor.Text = Loc.GetString(role == CMUMentorRole.Mentor ? "cmu-mentor-button-mentor-on" : "cmu-mentor-button-mentor");
        _apprentice.Text = Loc.GetString(role == CMUMentorRole.Apprentice
            ? "cmu-mentor-button-apprentice-on"
            : "cmu-mentor-button-apprentice");
    }
}
