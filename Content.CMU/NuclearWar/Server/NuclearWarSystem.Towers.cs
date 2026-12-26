using Content.Shared._RMC14.CCVar;
using Content.Shared.CMU14.NuclearWar;
using Content.Shared.GameTicking.Components;
using Robust.Shared.Configuration;

namespace Content.Server.CMU14.NuclearWar;

/// <summary>
///     Nuclear War lets the hive take communication towers as pylons earlier than other modes: the shared takeover
///     time is set for the round and put back when it ends.
/// </summary>
public sealed partial class NuclearWarSystem
{
    [Dependency] private IConfigurationManager _cfg = default!;

    /// <summary>The takeover time other modes use, held while Nuclear War overrides it.</summary>
    private int? _towerTakeoverBefore;

    protected override void Started(EntityUid uid, CMUNuclearWarRuleComponent component, GameRuleComponent gameRule,
        GameRuleStartedEvent args)
    {
        base.Started(uid, component, gameRule, args);
        AddNuclearEvolutionsToAll();
        if (component.Crash)
            return;
        _towerTakeoverBefore ??= _cfg.GetCVar(RMCCVars.RMCCommunicationTowerXenoTakeoverMinutes);
        _cfg.SetCVar(RMCCVars.RMCCommunicationTowerXenoTakeoverMinutes, NuclearRules.TowerTakeoverMinutes);
    }

    private void RestoreTowerTakeover()
    {
        if (_towerTakeoverBefore is not { } before)
            return;

        _cfg.SetCVar(RMCCVars.RMCCommunicationTowerXenoTakeoverMinutes, before);
        _towerTakeoverBefore = null;
    }
}
