using Content.Server.Administration;
using Content.Server.EUI;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Server.CMU14.AiNuclearWar;

[AdminCommand(AdminFlags.Admin)]
public sealed partial class CMUAiHiveCommand : LocalizedCommands
{
    [Dependency] private EuiManager _eui = default!;

    public override string Command => "cmuaihive";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (shell.Player is not { } player)
        {
            shell.WriteError(Loc.GetString("shell-cannot-run-command-from-server"));
            return;
        }

        _eui.OpenEui(new CMUAiHiveEui(), player);
    }
}
