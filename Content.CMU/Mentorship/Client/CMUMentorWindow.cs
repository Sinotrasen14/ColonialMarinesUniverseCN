using System.Numerics;
using Content.Shared.CMU14.Mentorship;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client.CMU14.Mentorship;

/// <summary>Where a mentor picks which apprentices to accept.</summary>
public sealed class CMUMentorWindow : DefaultWindow
{
    public static readonly CMUApprenticeTypes[] Choices =
    [
        CMUApprenticeTypes.Xeno,
        CMUApprenticeTypes.Rifleman,
        CMUApprenticeTypes.CombatTech,
        CMUApprenticeTypes.Corpsman,
        CMUApprenticeTypes.DroneOperator,
        CMUApprenticeTypes.MortarOperator,
        CMUApprenticeTypes.RadioOperator,
        CMUApprenticeTypes.Command,
        CMUApprenticeTypes.Medical,
        CMUApprenticeTypes.Flight,
    ];

    /// <summary>The types picked, or none to stop being a mentor.</summary>
    public event Action<CMUApprenticeTypes>? OnConfirm;

    private readonly Dictionary<CMUApprenticeTypes, CheckBox> _boxes = new();

    /// <param name="current">What the player teaches already, or none if they are no mentor yet.</param>
    public CMUMentorWindow(CMUApprenticeTypes current)
    {
        Title = Loc.GetString("cmu-mentor-window-title");
        MinSize = new Vector2(340, 240);

        var confirm = new Button { Text = Loc.GetString("cmu-mentor-window-confirm"), HorizontalExpand = true };
        var root = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 6,
            Margin = new Thickness(8),
            Children = { new Label { Text = Loc.GetString("cmu-mentor-window-text") } },
        };

        foreach (var type in Choices)
        {
            if (type == CMUApprenticeTypes.Command)
                root.AddChild(new Label { Text = Loc.GetString("cmu-mentor-window-groups"), StyleClasses = { "LabelSubText" } });

            // The groups also say which jobs they hold.
            var name = ((type & CMUApprenticeTypes.Groups) != 0 ? "cmu-mentor-window-group-" : "cmu-mentor-type-") + type;
            var box = new CheckBox { Text = Loc.GetString(name), Pressed = (current & type) != 0 };
            box.OnToggled += _ => confirm.Disabled = Picked() == CMUApprenticeTypes.None;
            _boxes.Add(type, box);
            root.AddChild(box);
        }

        confirm.Disabled = Picked() == CMUApprenticeTypes.None;
        confirm.OnPressed += _ => Finish(Picked());
        root.AddChild(new Robust.Client.UserInterface.Control { VerticalExpand = true });
        root.AddChild(confirm);

        if (current != CMUApprenticeTypes.None)
        {
            var stop = new Button { Text = Loc.GetString("cmu-mentor-window-stop"), HorizontalExpand = true };
            stop.OnPressed += _ => Finish(CMUApprenticeTypes.None);
            root.AddChild(stop);
        }

        Contents.AddChild(root);
    }

    private CMUApprenticeTypes Picked()
    {
        var types = CMUApprenticeTypes.None;
        foreach (var (type, box) in _boxes)
        {
            if (box.Pressed)
                types |= type;
        }

        return types;
    }

    private void Finish(CMUApprenticeTypes types)
    {
        OnConfirm?.Invoke(types);
        Close();
    }
}
