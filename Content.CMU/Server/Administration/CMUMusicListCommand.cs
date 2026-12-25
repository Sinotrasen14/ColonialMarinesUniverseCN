using Content.Server.Administration;
using Content.Server.EUI;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Server.CMU14.Administration;

[AdminCommand(AdminFlags.Fun)]
public sealed partial class CMUMusicListCommand : LocalizedCommands
{
    [Dependency] private EuiManager _eui = default!;

    public override string Command => "cmumusiclist";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (shell.Player is not { } player)
        {
            shell.WriteError(Loc.GetString("shell-cannot-run-command-from-server"));
            return;
        }

        _eui.OpenEui(new CMUMusicListEui(), player);
    }
}
