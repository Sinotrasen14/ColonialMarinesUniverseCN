using System.Linq;
using Content.Server.Administration;
using Content.Shared.Administration;
using Robust.Shared.Console;
using Robust.Shared.Prototypes;

namespace Content.Server.CMU14.AiNuclearWar;

/// <summary>Spawns AI xenos where the admin stands, in any mode, to test how they fight and build.</summary>
[AdminCommand(AdminFlags.Spawn)]
public sealed partial class CMUAiXenoCommand : LocalizedEntityCommands
{
    [Dependency] private CMUAiHiveRuleSystem _hive = default!;

    private const int MaxCount = 30;
    private const int MaxLimit = 1000;
    private const string Builder = "builder";

    private static readonly Dictionary<string, EntProtoId> Castes = new()
    {
        ["drone"] = "CMXenoDrone",
        ["runner"] = "CMXenoRunner",
        ["defender"] = "CMXenoDefender",
        ["sentinel"] = "CMXenoSentinel",
        ["warrior"] = "CMXenoWarrior",
        ["lurker"] = "CMXenoLurker",
        ["spitter"] = "CMXenoSpitter",
        ["hivelord"] = "CMXenoHivelord",
        ["ravager"] = "CMXenoRavager",
        ["crusher"] = "RMCXenoCrusher",
        ["praetorian"] = "CMXenoPraetorian",
        ["boiler"] = "RMCXenoBoiler",
    };

    public override string Command => "cmu-ai-xeno";

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args) => args.Length switch
    {
        1 => CompletionResult.FromHintOptions(Castes.Keys.Append(Builder).Append("limit").Append("clear"), Loc.GetString("cmd-cmu-ai-xeno-hint-caste")),
        2 when args[0] == "limit" => CompletionResult.FromHint(Loc.GetString("cmd-cmu-ai-xeno-hint-walls", ("max", MaxLimit))),
        3 when args[0] == "limit" => CompletionResult.FromHint(Loc.GetString("cmd-cmu-ai-xeno-hint-traps", ("max", MaxLimit))),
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

        if (args.Length > 0 && args[0].ToLowerInvariant() == "limit")
        {
            SetLimits(shell, args);
            return;
        }

        var count = 1;
        var builder = args.Length > 0 && args[0].ToLowerInvariant() == Builder;
        EntProtoId caste = default;
        if (args.Length is < 1 or > 2 || !builder && !Castes.TryGetValue(args[0].ToLowerInvariant(), out caste) ||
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

        var spawned = builder ? _hive.SpawnTestBuilders(admin, count) : _hive.SpawnTestXenos(admin, caste, count);
        if (spawned == 0)
            shell.WriteError(Loc.GetString("cmd-cmu-ai-xeno-no-hive"));
        else
            shell.WriteLine(Loc.GetString("cmd-cmu-ai-xeno-spawned", ("count", spawned), ("caste", args[0])));
    }

    /// <summary>Without numbers it only shows the limits.</summary>
    private void SetLimits(IConsoleShell shell, string[] args)
    {
        int? walls = null;
        int? traps = null;
        if (args.Length > 3 || !TryLimit(1, ref walls) || !TryLimit(2, ref traps))
        {
            shell.WriteError(Help);
            return;
        }

        _hive.BlockLimit = walls ?? _hive.BlockLimit;
        _hive.TrapLimit = traps ?? _hive.TrapLimit;
        var limits = _hive.BuildLimits();
        shell.WriteLine(Loc.GetString("cmd-cmu-ai-xeno-limits", ("walls", limits.Blocks), ("traps", limits.Traps)));

        bool TryLimit(int index, ref int? limit)
        {
            if (args.Length <= index)
                return true;
            if (!int.TryParse(args[index], out var value) || value is < 0 or > MaxLimit)
                return false;

            limit = value;
            return true;
        }
    }
}
