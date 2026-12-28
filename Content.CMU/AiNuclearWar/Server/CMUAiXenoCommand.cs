using System.Linq;
using Content.Server.Administration;
using Content.Shared.Administration;
using Robust.Shared.Console;
using Robust.Shared.Prototypes;

namespace Content.Server.CMU14.AiNuclearWar;

/// <summary>Spawns AI xenos where the admin stands, in any mode, to test how they fight.</summary>
[AdminCommand(AdminFlags.Spawn)]
public sealed partial class CMUAiXenoCommand : LocalizedEntityCommands
{
    [Dependency] private CMUAiHiveRuleSystem _hive = default!;

    private const int MaxCount = 30;

    private static readonly Dictionary<string, EntProtoId> Castes = new()
    {
        ["drone"] = "CMXenoDrone",
        ["runner"] = "CMXenoRunner",
        ["defender"] = "CMXenoDefender",
        ["warrior"] = "CMXenoWarrior",
        ["lurker"] = "CMXenoLurker",
        ["ravager"] = "CMXenoRavager",
        ["crusher"] = "RMCXenoCrusher",
    };

    public override string Command => "cmu-ai-xeno";

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args) => args.Length switch
    {
        1 => CompletionResult.FromHintOptions(Castes.Keys.Append("clear"), Loc.GetString("cmd-cmu-ai-xeno-hint-caste")),
        2 => CompletionResult.FromHint(Loc.GetString("cmd-cmu-ai-xeno-hint-count", ("max", MaxCount))),
        _ => CompletionResult.Empty,
    };

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args is ["clear"])
        {
            shell.WriteLine(Loc.GetString("cmd-cmu-ai-xeno-cleared", ("count", _hive.ClearTestXenos())));
            return;
        }

        var count = 1;
        if (args.Length is < 1 or > 2 || !Castes.TryGetValue(args[0].ToLowerInvariant(), out var caste) ||
            args.Length == 2 && !int.TryParse(args[1], out count) || count is < 1 or > MaxCount)
        {
            shell.WriteError(Help);
            return;
        }

        if (shell.Player?.AttachedEntity is not { } admin)
        {
            shell.WriteError(Loc.GetString("cmd-cmu-ai-xeno-no-body"));
            return;
        }

        var spawned = _hive.SpawnTestXenos(admin, caste, count);
        if (spawned == 0)
            shell.WriteError(Loc.GetString("cmd-cmu-ai-xeno-no-hive"));
        else
            shell.WriteLine(Loc.GetString("cmd-cmu-ai-xeno-spawned", ("count", spawned), ("caste", args[0])));
    }
}
