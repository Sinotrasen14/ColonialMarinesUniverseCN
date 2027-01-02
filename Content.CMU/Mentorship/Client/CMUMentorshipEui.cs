using System.Linq;
using System.Numerics;
using Content.Client.Administration.UI.CustomControls;
using Content.Client.Eui;
using Content.Shared.Administration;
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
        _window.OnAssign += OnAssign;
        _window.OnBind += OnBind;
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
        _window.OnAssign -= OnAssign;
        _window.OnBind -= OnBind;
        _window.Close();
        _window = null;
    }

    private void OnWindowClosed() => SendMessage(new CloseEuiMessage());
    private void OnRemove(NetUserId user, bool signOff) => SendMessage(new CMUMentorshipRemoveMsg(user, signOff));
    private void OnAssign(NetUserId user, CMUMentorRole role, CMUApprenticeTypes types) =>
        SendMessage(new CMUMentorshipAssignMsg(user, role, types));
    private void OnBind(NetUserId mentor, NetUserId apprentice) =>
        SendMessage(new CMUMentorshipBindMsg(mentor, apprentice));
}

public sealed class CMUMentorshipWindow : DefaultWindow
{
    /// <summary>The player, and whether to take them off the list or only break up their pair.</summary>
    public event Action<NetUserId, bool>? OnRemove;
    public event Action<NetUserId, CMUMentorRole, CMUApprenticeTypes>? OnAssign;
    /// <summary>The mentor and the apprentice to pair.</summary>
    public event Action<NetUserId, NetUserId>? OnBind;

    private readonly Label _summary = new() { StyleClasses = { "LabelKeyText" } };
    // GridContainer swaps the two separations when it places its children, so keep them equal.
    private readonly GridContainer _table = new() { Columns = 7, HSeparationOverride = 8, VSeparationOverride = 8 };
    private List<CMUMentorEntry>? _entries;

    private readonly PersonPicker _mentors = new();
    private readonly PersonPicker _apprentices = new();
    private readonly Button _bind = new() { Text = Loc.GetString("cmu-mentor-admin-bind"), Disabled = true };

    private readonly Label _picked = new() { ClipText = true };
    private readonly Dictionary<CMUApprenticeTypes, CheckBox> _types = new();
    private readonly Button _makeMentor = new() { Text = Loc.GetString("cmu-mentor-admin-make-mentor"), HorizontalExpand = true };
    private readonly Button _makeApprentice = new() { Text = Loc.GetString("cmu-mentor-admin-make-apprentice"), HorizontalExpand = true };
    private PlayerInfo? _player;

    public CMUMentorshipWindow()
    {
        Title = Loc.GetString("cmu-mentor-admin-title");
        MinSize = new Vector2(1160, 640);
        Contents.AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 12,
            Margin = new Thickness(8),
            Children =
            {
                new BoxContainer
                {
                    Orientation = BoxContainer.LayoutOrientation.Vertical,
                    SeparationOverride = 6,
                    HorizontalExpand = true,
                    Children =
                    {
                        _summary,
                        new ScrollContainer { HorizontalExpand = true, VerticalExpand = true, Children = { _table } },
                        CreateBind(),
                    },
                },
                CreateAssign(),
            },
        });
    }

    /// <summary>Where an admin pairs two of those signed up.</summary>
    private Control CreateBind()
    {
        _bind.OnPressed += _ =>
        {
            if (_mentors.Picked is { } mentor && _apprentices.Picked is { } apprentice)
                OnBind?.Invoke(mentor, apprentice);
        };
        return new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 6,
            Children =
            {
                new Label { Text = Loc.GetString("cmu-mentor-admin-role-Mentor") },
                _mentors,
                new Label { Text = Loc.GetString("cmu-mentor-admin-role-Apprentice") },
                _apprentices,
                _bind,
            },
        };
    }

    /// <summary>Where an admin picks an online player to sign up.</summary>
    private Control CreateAssign()
    {
        var players = new PlayerListControl { VerticalExpand = true };
        players.OnSelectionChanged += player =>
        {
            _player = player;
            RefreshAssign();
        };

        var root = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 4,
            SetWidth = 280,
            Children =
            {
                new Label { Text = Loc.GetString("cmu-mentor-admin-assign"), StyleClasses = { "LabelKeyText" } },
                players,
                _picked,
                new Label { Text = Loc.GetString("cmu-mentor-admin-assign-types"), StyleClasses = { "LabelSubText" } },
            },
        };

        foreach (var type in CMUMentorWindow.Choices)
        {
            var box = new CheckBox { Text = Loc.GetString("cmu-mentor-type-" + type), Pressed = true };
            box.OnToggled += _ => RefreshAssign();
            _types.Add(type, box);
            root.AddChild(box);
        }

        _makeMentor.OnPressed += _ => Assign(CMUMentorRole.Mentor);
        _makeApprentice.OnPressed += _ => Assign(CMUMentorRole.Apprentice);
        root.AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 4,
            Children = { _makeMentor, _makeApprentice },
        });
        RefreshAssign();
        return root;
    }

    private void Assign(CMUMentorRole role)
    {
        if (_player is { } player)
            OnAssign?.Invoke(player.SessionId, role, PickedTypes());
    }

    private void RefreshAssign()
    {
        _picked.Text = _player == null
            ? Loc.GetString("cmu-mentor-admin-assign-pick")
            : Loc.GetString("cmu-mentor-admin-assign-picked", ("player", _player.Username));
        var online = _player is { Connected: true };
        _makeMentor.Disabled = !online || PickedTypes() == CMUApprenticeTypes.None;
        _makeApprentice.Disabled = !online;
    }

    private CMUApprenticeTypes PickedTypes() =>
        _types.Where(t => t.Value.Pressed).Aggregate(CMUApprenticeTypes.None, (types, t) => types | t.Key);

    public void UpdateState(List<CMUMentorEntry> entries)
    {
        // Rebuilding the buttons every second would swallow clicks.
        if (_entries != null && _entries.SequenceEqual(entries))
            return;

        _entries = entries;
        var mentors = entries.Count(e => e.Role == CMUMentorRole.Mentor);
        _summary.Text = Loc.GetString("cmu-mentor-admin-summary", ("mentors", mentors), ("apprentices", entries.Count - mentors),
            ("pairs", entries.Count(e => e.Role == CMUMentorRole.Mentor && e.Partner != null)));

        _mentors.SetPeople(entries.Where(e => e.Role == CMUMentorRole.Mentor));
        _apprentices.SetPeople(entries.Where(e => e.Role == CMUMentorRole.Apprentice));
        _bind.Disabled = _mentors.Picked == null || _apprentices.Picked == null;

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

    /// <summary>A drop-down of players that keeps its choice when the list changes.</summary>
    private sealed class PersonPicker : OptionButton
    {
        private List<(NetUserId User, string Name)> _people = new();

        public NetUserId? Picked => _people.Count == 0 ? null : _people[SelectedId].User;

        public PersonPicker()
        {
            HorizontalExpand = true;
            Disabled = true;
            OnItemSelected += args => SelectId(args.Id);
        }

        public void SetPeople(IEnumerable<CMUMentorEntry> entries)
        {
            // Filling it again would empty the list while it is open.
            var people = entries.Select(e => (e.User, e.Name)).ToList();
            if (_people.SequenceEqual(people))
                return;

            var picked = Picked;
            Clear();
            _people = people;
            foreach (var (_, name) in people)
                AddItem(name);

            Disabled = people.Count == 0;
            var index = people.FindIndex(p => p.User == picked);
            if (index != -1)
                SelectId(index);
        }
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
