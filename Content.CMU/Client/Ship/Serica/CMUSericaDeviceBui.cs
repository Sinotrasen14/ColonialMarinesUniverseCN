using System.Numerics;
using Content.Client.CMU14.Interface;
using Content.Shared.CMU14.Ship.Serica;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client.CMU14.Ship.Serica;

public sealed class CMUSericaDeviceBui(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private CMUSericaDeviceWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<CMUSericaDeviceWindow>();
        _window.Command += (cmd, number, note) => SendMessage(new CMUSericaDeviceMessage(cmd, number, note));
        if (State is CMUSericaDeviceState state)
            _window.Refresh(state);
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        if (state is CMUSericaDeviceState device)
            _window?.Refresh(device);
    }
}

public sealed class CMUSericaDeviceWindow : DefaultWindow
{
    public event Action<SericaCommand, int, string>? Command;
    private readonly Label _status;
    private readonly LineEdit _input = new() { HorizontalExpand = true };
    private readonly LineEdit _note = new() { HorizontalExpand = true };
    private readonly Label _field = new();
    private readonly Dictionary<SericaCommand, Button> _buttons = new();
    private bool _initialized;

    public CMUSericaDeviceWindow()
    {
        MinSize = new Vector2(410, 390);
        var kit = new CrtConsoleKit();
        kit.Root.AddChild(kit.Header(Loc.GetString("cmu-serica-panel"), out _));
        _status = new Label { FontOverride = kit.Small };
        kit.Root.AddChild(_status);
        var field = CrtConsoleKit.Row();
        field.AddChild(_field);
        field.AddChild(_input);
        kit.Root.AddChild(field);
        _note.PlaceHolder = Loc.GetString("cmu-serica-incident");
        kit.Root.AddChild(_note);
        var actions = new GridContainer { Columns = 2, HorizontalExpand = true };
        foreach (var command in Enum.GetValues<SericaCommand>())
        {
            var button = kit.Button(Loc.GetString($"cmu-serica-action-{command.ToString().ToLowerInvariant()}"));
            button.HorizontalExpand = true;
            button.OnPressed += _ =>
            {
                int.TryParse(_input.Text, out var value);
                Command?.Invoke(command, value, _note.Text);
            };
            actions.AddChild(button);
            _buttons.Add(command, button);
        }
        kit.Root.AddChild(actions);
        Contents.AddChild(kit.Tube);
    }

    public void Refresh(CMUSericaDeviceState state)
    {
        Title = state.Title;
        _status.Text = state.Status;
        _input.Visible = _field.Visible = state.Field != null;
        _field.Text = state.Field;
        _note.Visible = state.Report;
        if (!_initialized)
        {
            _input.Text = state.Value.ToString();
            _initialized = true;
        }
        foreach (var (command, button) in _buttons)
            button.Visible = Array.IndexOf(state.Commands, command) >= 0;
    }
}
