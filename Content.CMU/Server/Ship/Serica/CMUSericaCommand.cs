using Content.Server.Administration;
using Content.Shared.Administration;
using Content.Shared.CMU14.Ship.Serica;
using Robust.Shared.Console;

namespace Content.Server.CMU14.Ship.Serica;

/// <summary>CNCMU: the admin flight controls of USS Serica, which otherwise need VV.</summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class CMUSericaCommand : LocalizedCommands
{
    private const string Land = "land";
    private const string Launch = "launch";

    [Dependency] private IEntityManager _entities = default!;

    public override string Command => "cmuserica";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length != 1 || args[0] is not (Land or Launch))
        {
            shell.WriteError(Help);
            return;
        }

        var landing = args[0] == Land;
        var found = false;
        var ordered = false;
        var ships = _entities.EntityQueryEnumerator<CMUSericaFlightComponent, CMUSericaDeckComponent>();
        while (ships.MoveNext(out _, out var flight, out var deck))
        {
            found = true;
            if (landing && deck.Phase is CMUSericaPhase.Selecting or CMUSericaPhase.Orbit)
            {
                flight.ForceLanding = true;
                ordered = true;
            }
            else if (!landing && deck.Phase is CMUSericaPhase.Landed or CMUSericaPhase.Charging)
            {
                flight.ForceRelaunch = true;
                ordered = true;
            }
        }

        if (!found)
            shell.WriteError(Loc.GetString("cmd-cmuserica-none"));
        else if (!ordered)
            shell.WriteError(Loc.GetString($"cmd-cmuserica-{args[0]}-refused"));
        else
            shell.WriteLine(Loc.GetString($"cmd-cmuserica-{args[0]}-ordered"));
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
        => args.Length == 1 ? CompletionResult.FromHintOptions([Land, Launch], "<land|launch>") : CompletionResult.Empty;
}
