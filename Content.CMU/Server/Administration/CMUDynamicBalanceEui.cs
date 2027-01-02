using System.Threading;
using Content.Server.Administration;
using Content.Server.Administration.Managers;
using Content.Server.Chat.Managers;
using Content.Server.CMU14.Eord;
using Content.Server.CMU14.NuclearWar;
using Content.Server.EUI;
using Content.Shared._RMC14.CCVar;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared.Administration;
using Content.Shared.Administration.Logs;
using Content.Shared.CMU14.Administration;
using Content.Shared.CMU14.CCVar;
using Content.Shared.CMU14.Eord;
using Content.Shared.CMU14.NuclearWar;
using Content.Shared.Database;
using Content.Shared.Eui;
using Robust.Shared.Configuration;
using Timer = Robust.Shared.Timing.Timer;

namespace Content.Server.CMU14.Administration;

public sealed partial class CMUDynamicBalanceEui : BaseEui
{
    [Dependency] private IAdminManager _admin = default!;
    [Dependency] private ISharedAdminLogManager _adminLog = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IEntityManager _entities = default!;

    private readonly CancellationTokenSource _refresh = new();

    public override void Opened()
    {
        _admin.OnPermsChanged += OnAdminPermsChanged;
        StateDirty();
        Timer.SpawnRepeating(TimeSpan.FromSeconds(1), StateDirty, _refresh.Token);
    }

    public override void Closed()
    {
        _admin.OnPermsChanged -= OnAdminPermsChanged;
        _refresh.Cancel();
        _refresh.Dispose();
    }

    private void OnAdminPermsChanged(AdminPermsChangedEventArgs args)
    {
        if (args.Player == Player && !_admin.HasAdminFlag(Player, AdminFlags.Admin))
            Close();
    }

    private CMUDynamicBalanceValues GetValues() => new(
        _config.GetCVar(RMCCVars.CMXenoDamageReceivedMultiplier),
        _config.GetCVar(RMCCVars.CMXenoSpeedMultiplier),
        _config.GetCVar(RMCCVars.CMXenoDamageDealtMultiplier),
        _config.GetCVar(AU14CCVars.RespawnEnabled),
        _config.GetCVar(AU14CCVars.RespawnMinutes),
        _config.GetCVar(CMUEordCCVars.Enabled),
        _config.GetCVar(AU14CCVars.GovforPerTierThreeSlot),
        _config.GetCVar(AU14CCVars.GovforPerXenoSlot),
        _config.GetCVar(AU14CCVars.GovforForQueen),
        _config.GetCVar(AU14CCVars.QueenSeverChance),
        _config.GetCVar(AU14CCVars.AutoBalance),
        _config.GetCVar(AU14CCVars.XenoBalanceArmor),
        _config.GetCVar(AU14CCVars.BalanceShiftStep),
        CMUBalanceWeights.Read(_config));

    public override EuiStateBase GetNewState()
    {
        var hives = new List<CMUDynamicBalanceHive>();
        var query = _entities.EntityQueryEnumerator<HiveComponent, MetaDataComponent>();
        while (query.MoveNext(out var id, out var hive, out var metadata))
        {
            hives.Add(new CMUDynamicBalanceHive(_entities.GetNetEntity(id), metadata.EntityName,
                hive.BurrowedLarva, hive.BurrowedLarvaEnabled));
        }

        hives.Sort((left, right) => StringComparer.Ordinal.Compare(left.Name, right.Name));
        var war = _entities.System<NuclearWarSystem>();
        return new CMUDynamicBalanceState(GetValues(), hives, war.GetBalanceScore(),
            _config.GetCVar(AU14CCVars.XenoBalanceShift), war.GetBalanceHistory());
    }

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);
        if (IsShutDown || !_admin.HasAdminFlag(Player, AdminFlags.Admin))
            return;

        switch (msg)
        {
            case CMUDynamicBalanceSetMsg set when set.Values.IsValid:
                var old = GetValues();
                var values = set.Values;
                if (old == values)
                    return;

                _config.SetCVar(RMCCVars.CMXenoDamageReceivedMultiplier, values.DamageReceived);
                _config.SetCVar(RMCCVars.CMXenoSpeedMultiplier, values.Speed);
                _config.SetCVar(RMCCVars.CMXenoDamageDealtMultiplier, values.DamageDealt);
                _config.SetCVar(AU14CCVars.RespawnEnabled, values.RespawnEnabled);
                _config.SetCVar(AU14CCVars.RespawnMinutes, values.RespawnMinutes);
                _config.SetCVar(CMUEordCCVars.Enabled, values.EordEnabled);
                _config.SetCVar(AU14CCVars.GovforPerTierThreeSlot, values.GovforPerTierThree);
                _config.SetCVar(AU14CCVars.GovforPerXenoSlot, values.GovforPerXeno);
                _config.SetCVar(AU14CCVars.GovforForQueen, values.GovforForQueen);
                _config.SetCVar(AU14CCVars.QueenSeverChance, values.QueenSeverChance);
                _config.SetCVar(AU14CCVars.AutoBalance, values.AutoBalance);
                _config.SetCVar(AU14CCVars.XenoBalanceArmor, values.BalanceArmor);
                _config.SetCVar(AU14CCVars.BalanceShiftStep, values.ShiftStep);
                values.Weights.Write(_config);
                _adminLog.Add(LogType.Action, LogImpact.High,
                    $"{Player.Name} changed dynamic balance from {old} to {values}");
                break;

            case CMUDynamicBalanceShiftMsg shift:
                var before = _config.GetCVar(AU14CCVars.XenoBalanceShift);
                if (!_entities.System<NuclearWarSystem>().TrySetBalanceShift(shift.Shift))
                    return;

                _adminLog.Add(LogType.Action, LogImpact.High,
                    $"{Player.Name} changed the xeno balance shift from {before} to {_config.GetCVar(AU14CCVars.XenoBalanceShift)}");
                break;

            case CMUDynamicBalanceEordDraftMsg:
                if (_entities.System<CMUEordRuleSystem>().DraftEveryone() is not { } drafted)
                {
                    _chat.DispatchServerMessage(Player, Loc.GetString("cmu-dynamic-balance-eord-draft-failed"));
                    return;
                }

                _chat.DispatchServerMessage(Player, Loc.GetString("cmu-dynamic-balance-eord-drafted", ("count", drafted)));
                _adminLog.Add(LogType.Action, LogImpact.High, $"{Player.Name} sent {drafted} players to EORD");
                break;

            case CMUDynamicBalanceLarvaMsg larva when larva.Delta is 1 or -1:
                if (!_entities.TryGetEntity(larva.Hive, out var id) ||
                    !_entities.TryGetComponent<HiveComponent>(id, out var hive) || !hive.BurrowedLarvaEnabled ||
                    larva.Delta < 0 && hive.BurrowedLarva <= 0 ||
                    larva.Delta > 0 && hive.BurrowedLarva == int.MaxValue)
                    return;

                var previous = hive.BurrowedLarva;
                _entities.System<SharedXenoHiveSystem>().ChangeBurrowedLarva((id.Value, hive), larva.Delta);
                _adminLog.Add(LogType.Action, LogImpact.High,
                    $"{Player.Name} changed hive {id} burrowed larva from {previous} to {hive.BurrowedLarva}");
                break;

            default:
                return;
        }

        StateDirty();
    }
}
