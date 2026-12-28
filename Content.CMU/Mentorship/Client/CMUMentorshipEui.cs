using System.Linq;
using System.Numerics;
using Content.Client.Eui;
using Content.Shared.CMU14.Mentorship;
using Content.Shared.Eui;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Network;

namespace Content.Client.CMU14.Mentorship;

[UsedImplicitly]
public sealed class CMUMentorshipEui : BaseEui
{
    private CMUMentorshipWindow? _window;

    public override void Opened()
    {
        _window = new CMUMentorshipWindow();
        _window.OnClose += OnWindowClosed;
        _window.OnRemove += OnRemove;
        _window.OpenCentered();
    }

    public override void HandleState(EuiStateBase state)
    {
        if (state is CMUMentorshipEuiState mentorship)
            _window?.UpdateState(mentorship.Entries);
    }

    public override void Closed()
    {
        if (_window == null)
            return;

        _window.OnClose -= OnWindowClosed;
        _window.OnRemove -= OnRemove;
        _window.Close();
        _window = null;
    }

    private void OnWindowClosed() => SendMessage(new CloseEuiMessage());
    private void OnRemove(NetUserId user, bool signOff) => SendMessage(new CMUMentorshipRemoveMsg(user, signOff));
}

public sealed class CMUMentorshipWindow : DefaultWindow
{
    /// <summary>The player, and whether to take them off the list or only break up their pair.</summary>
    public event Action<NetUserId, bool>? OnRemove;

    private readonly Label _summary = new() { StyleClasses = { "LabelKeyText" } };
    // GridContainer swaps the two separations when it places its children, so keep them equal.
    private readonly GridContainer _table = new() { Columns = 7, HSeparationOverride = 8, VSeparationOverride = 8 };
    private List<CMUMentorEntry>? _entries;

    public CMUMentorshipWindow()
    {
        Title = Loc.GetString("cmu-mentor-admin-title");
        MinSize = new Vector2(900, 420);
        Contents.AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 6,
            Margin = new Thickness(8),
            Children =
            {
                _summary,
                new ScrollContainer { HorizontalExpand = true, VerticalExpand = true, Children = { _table } },
            },
        });
    }

    public void UpdateState(List<CMUMentorEntry> entries)
    {
        // Rebuilding the buttons every second would swallow clicks.
        if (_entries != null && _entries.SequenceEqual(entries))
            return;

        _entries = entries;
        var mentors = entries.Count(e => e.Role == CMUMentorRole.Mentor);
        _summary.Text = Loc.GetString("cmu-mentor-admin-summary", ("mentors", mentors), ("apprentices", entries.Count - mentors),
            ("pairs", entries.Count(e => e.Role == CMUMentorRole.Mentor && e.Partner != null)));

        _table.RemoveAllChildren();
        if (entries.Count == 0)
            return;

        foreach (var column in new[] { "player", "role", "types", "status", "partner" })
            _table.AddChild(new Label { Text = Loc.GetString("cmu-mentor-admin-column-" + column), StyleClasses = { "LabelSubText" } });
        _table.AddChild(new Control());
        _table.AddChild(new Control());

        foreach (var entry in entries)
            AddRow(entry);
    }

    private void AddRow(CMUMentorEntry entry)
    {
        AddText(entry.Name);
        AddText(Loc.GetString("cmu-mentor-admin-role-" + entry.Role));
        AddText(TypesText(entry.Types));
        var status = Loc.GetString("cmu-mentor-admin-status-" + entry.Status);
        AddText(entry.Body == null ? status : Loc.GetString("cmu-mentor-admin-status-body", ("status", status), ("body", entry.Body)));
        AddText(entry.Partner ?? Loc.GetString("cmu-mentor-admin-none"));

        var unbind = new Button { Text = Loc.GetString("cmu-mentor-admin-unbind"), Disabled = entry.Partner == null };
        unbind.OnPressed += _ => OnRemove?.Invoke(entry.User, false);
        _table.AddChild(unbind);

        var signOff = new Button { Text = Loc.GetString("cmu-mentor-admin-sign-off-" + entry.Role) };
        signOff.OnPressed += _ => OnRemove?.Invoke(entry.User, true);
        _table.AddChild(signOff);
    }

    private void AddText(string text) => _table.AddChild(new Label { Text = text });

    private static string TypesText(CMUApprenticeTypes types)
    {
        var names = CMUMentorWindow.Choices
            .Where(type => (types & type) != 0)
            .Select(type => Loc.GetString("cmu-mentor-type-" + type))
            .ToList();
        return names.Count == 0 ? Loc.GetString("cmu-mentor-admin-none") : string.Join(" / ", names);
    }
}
