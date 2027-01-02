using System.Globalization;
using System.Linq;
using Content.Server.Administration;
using Content.Shared.Administration;
using Content.Shared.CMU14.AiNuclearWar;
using Robust.Shared.Console;
using Robust.Shared.Prototypes;

namespace Content.Server.CMU14.AiNuclearWar;

/// <summary>Spawns AI xenos where the admin stands, in any mode, to test how they fight and build.</summary>
[AdminCommand(AdminFlags.Spawn)]
public sealed partial class CMUAiXenoCommand : LocalizedEntityCommands
{
    [Dependency] private CMUAiHiveRuleSystem _hive = default!;

    private const int MaxCount = 30;
    private const int MaxLimit = 3000;
    private const string Builder = "builder";
    private static readonly (float Min, float Max) HealthRange = CMUAiHiveSettings.Range(CMUAiHiveSetting.Health);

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
        ["bull"] = "CMXenoBull",
        ["reaper"] = "CMXenoReaper",
        ["despoiler"] = "RMCXenoDespoiler",
        ["gardener"] = "CMXenoDroneGardener",
        ["healer"] = "CMXenoDroneHealer",
        ["gambler"] = "CMXenoDroneGambler",
        ["acider"] = "RMCXenoRunnerAcider",
        ["steelcrest"] = "CMXenoDefenderSteelcrest",
        ["heatshield"] = "CMXenoDefenderHeatshield",
        ["toxic"] = "RMCXenoSentinelToxic",
        ["bulwark"] = "CMXenoWarriorBulwark",
        ["vampire"] = "RMCXenoLurkerVampire",
        ["venator"] = "CMXenoSpitterVenator",
        ["alchemist"] = "CMXenoSpitterAlchemist",
        ["whisperer"] = "CMXenoHivelordResinWhisperer",
        ["designer"] = "CMXenoHivelordDesigner",
        ["berserker"] = "RMCXenoRavagerBerserker",
        ["hedgehog"] = "RMCXenoRavagerHedgehog",
        ["charger"] = "RMCXenoCrusherCharger",
        ["valkyrie"] = "RMCXenoPraetorianValkyrie",
        ["dancer"] = "RMCXenoPraetorianDancer",
        ["vanguard"] = "RMCXenoPraetorianVanguard",
        ["oppressor"] = "RMCXenoPraetorianOppressor",
        ["sapper"] = "RMCXenoBoilerSapper",
    };

    public override string Command => "cmu-ai-xeno";

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args) => args.Length switch
    {
        1 => CompletionResult.FromHintOptions(Castes.Keys.Append(Builder).Append("limit").Append("show").Append("clear"), Loc.GetString("cmd-cmu-ai-xeno-hint-caste")),
        2 when args[0] == "limit" => CompletionResult.FromHint(Loc.GetString("cmd-cmu-ai-xeno-hint-walls", ("max", MaxLimit))),
        3 when args[0] == "limit" => CompletionResult.FromHint(Loc.GetString("cmd-cmu-ai-xeno-hint-traps", ("max", MaxLimit))),
        4 when args[0] == "limit" => CompletionResult.FromHint(Loc.GetString("cmd-cmu-ai-xeno-hint-nodes", ("max", MaxLimit))),
        2 => CompletionResult.FromHint(Loc.GetString("cmd-cmu-ai-xeno-hint-count", ("max", MaxCount))),
        3 => CompletionResult.FromHint(Loc.GetString("cmd-cmu-ai-xeno-hint-health", ("min", HealthRange.Min), ("max", HealthRange.Max))),
        _ => CompletionResult.Empty,
    };

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args is ["clear"])
        {
            shell.WriteLine(Loc.GetString("cmd-cmu-ai-xeno-cleared", ("count", _hive.ClearTestXenos())));
            return;
        }

        if (args is ["show"])
        {
            if (shell.Player is not { } viewer)
                shell.WriteError(Loc.GetString("shell-cannot-run-command-from-server"));
            else
                shell.WriteLine(Loc.GetString(_hive.ToggleOverlay(viewer) ? "cmd-cmu-ai-xeno-shown" : "cmd-cmu-ai-xeno-hidden"));
            return;
        }

        if (args.Length > 0 && args[0].ToLowerInvariant() == "limit")
        {
            SetLimits(shell, args);
            return;
        }

        var count = 1;
        float? health = null;
        var builder = args.Length > 0 && args[0].ToLowerInvariant() == Builder;
        EntProtoId caste = default;
        if (args.Length is < 1 or > 3 || !builder && !Castes.TryGetValue(args[0].ToLowerInvariant(), out caste) ||
            args.Length >= 2 && !int.TryParse(args[1], out count) || count is < 1 or > MaxCount ||
            args.Length == 3 && !TryHealth(args[2], out health))
        {
            shell.WriteError(Help);
            return;
        }

        if (shell.Player?.AttachedEntity is not { } admin)
        {
            shell.WriteError(Loc.GetString("cmd-cmu-ai-xeno-no-body"));
            return;
        }

        var spawned = builder ? _hive.SpawnTestBuilders(admin, count, health) : _hive.SpawnTestXenos(admin, caste, count, health);
        if (spawned == 0)
            shell.WriteError(Loc.GetString("cmd-cmu-ai-xeno-no-hive"));
        else
            shell.WriteLine(Loc.GetString("cmd-cmu-ai-xeno-spawned", ("count", spawned), ("caste", args[0])));
    }

    private static bool TryHealth(string text, out float? health)
    {
        health = null;
        if (!float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ||
            !(value >= HealthRange.Min && value <= HealthRange.Max))
            return false;

        health = value;
        return true;
    }

    /// <summary>Without numbers it only shows the limits.</summary>
    private void SetLimits(IConsoleShell shell, string[] args)
    {
        int? walls = null;
        int? traps = null;
        int? nodes = null;
        if (args.Length > 4 || !TryLimit(1, ref walls) || !TryLimit(2, ref traps) || !TryLimit(3, ref nodes))
        {
            shell.WriteError(Help);
            return;
        }

        _hive.BlockLimit = walls ?? _hive.BlockLimit;
        _hive.TrapLimit = traps ?? _hive.TrapLimit;
        _hive.NodeLimit = nodes ?? _hive.NodeLimit;
        var limits = _hive.BuildLimits();
        shell.WriteLine(Loc.GetString("cmd-cmu-ai-xeno-limits", ("walls", limits.Blocks), ("traps", limits.Traps), ("nodes", limits.Nodes)));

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
