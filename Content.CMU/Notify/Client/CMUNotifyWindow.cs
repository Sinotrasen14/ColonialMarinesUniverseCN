using System.Numerics;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Utility;

namespace Content.Client.CMU14.Notify;

public sealed class CMUNotifyWindow : DefaultWindow
{
    private readonly CheckBox _hide = new() { Text = Loc.GetString("cmu-notify-hide") };

    /// <summary>Whether the player asked not to see this message again.</summary>
    public bool Hide => _hide.Pressed;

    public CMUNotifyWindow(string message)
    {
        Title = Loc.GetString("cmu-notify-title");
        MinSize = new Vector2(420, 260);
        SetSize = new Vector2(520, 360);

        var text = new RichTextLabel { HorizontalExpand = true, VerticalAlignment = VAlignment.Top };
        text.SetMessage(FormattedMessage.FromMarkupPermissive(message));

        var confirm = new Button { Text = Loc.GetString("cmu-notify-ok"), HorizontalExpand = true };
        confirm.OnPressed += _ => Close();

        Contents.AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 6,
            Margin = new Thickness(8),
            Children =
            {
                new ScrollContainer
                {
                    HScrollEnabled = false,
                    HorizontalExpand = true,
                    VerticalExpand = true,
                    Children = { text },
                },
                _hide,
                confirm,
            },
        });
    }
}
