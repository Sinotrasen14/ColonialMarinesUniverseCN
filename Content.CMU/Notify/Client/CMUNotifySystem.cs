using Content.Shared.CMU14.Notify;
using Robust.Shared.Configuration;

namespace Content.Client.CMU14.Notify;

/// <summary>Opens the server's message, unless the player asked not to see that one again.</summary>
public sealed partial class CMUNotifySystem : EntitySystem
{
    [Dependency] private IConfigurationManager _config = default!;

    private CMUNotifyWindow? _window;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<CMUNotifyShowEvent>(OnShow);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _window?.Close();
    }

    private void OnShow(CMUNotifyShowEvent ev)
    {
        var id = GetId(ev.Message);
        if (!ev.Preview && _config.GetCVar(CMUNotifyCCVars.Hidden) == id)
            return;

        _window?.Close();
        var window = new CMUNotifyWindow(ev.Message);
        window.OnClose += () =>
        {
            if (_window == window)
                _window = null;
            if (!window.Hide)
                return;

            _config.SetCVar(CMUNotifyCCVars.Hidden, id);
            _config.SaveToFile();
        };
        _window = window;
        window.OpenCentered();
    }

    /// <summary>A hash that stays the same between runs, unlike string.GetHashCode. A new text shows again.</summary>
    private static string GetId(string message)
    {
        var hash = 14695981039346656037UL;
        foreach (var c in message)
        {
            hash = unchecked((hash ^ c) * 1099511628211UL);
        }

        return hash.ToString("x16");
    }
}
