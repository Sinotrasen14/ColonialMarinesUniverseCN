using Content.Server.Administration;
using Content.Server.Administration.Logs;
using Content.Shared.Administration;
using Content.Shared.Database;
using Robust.Shared.Console;

namespace Content.Server.CMU14.Notify;

/// <summary>Sets the message every player sees when they ready up or join.</summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class CMUNotifyCommand : LocalizedCommands
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IEntityManager _entities = default!;

    public override string Command => "cmunotify";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        var notify = _entities.System<CMUNotifySystem>();
        if (args.Length == 0)
        {
            shell.WriteLine(notify.Message.Length == 0
                ? Loc.GetString("cmu-notify-none")
                : Loc.GetString("cmu-notify-current", ("message", notify.Message)));
            shell.WriteLine(Help);
            return;
        }

        var clear = args.Length == 1 && args[0] == "clear";
        var message = clear ? string.Empty : GetText(argStr);
        if (message.Length > CMUNotifySystem.MaxLength)
        {
            shell.WriteError(Loc.GetString("cmu-notify-too-long", ("max", CMUNotifySystem.MaxLength)));
            return;
        }

        if (!notify.SetMessage(message))
            shell.WriteError(Loc.GetString("cmu-notify-not-saved"));

        shell.WriteLine(Loc.GetString(notify.Message.Length == 0 ? "cmu-notify-cleared" : "cmu-notify-set"));
        _adminLog.Add(LogType.Action, LogImpact.Medium,
            $"{shell.Player?.Name ?? "Server"} set the notify message to: {notify.Message}");
        if (shell.Player is { } player)
            notify.Preview(player);
    }

    /// <summary>The text as typed: the parsed arguments lose the backslash of a line break and repeated spaces.</summary>
    private string GetText(string line)
    {
        line = line.Trim();
        if (line.StartsWith(Command, StringComparison.OrdinalIgnoreCase))
            line = line[Command.Length..].Trim();
        if (line.Length > 1 && line[0] == '"' && line[^1] == '"')
            line = line[1..^1];
        return line.Replace("\\n", "\n").Trim();
    }
}
