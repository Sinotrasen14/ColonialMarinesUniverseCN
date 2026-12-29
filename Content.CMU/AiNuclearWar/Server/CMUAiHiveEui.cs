using System.Threading;
using Content.Server.Administration;
using Content.Server.Administration.Managers;
using Content.Server.EUI;
using Content.Shared.Administration;
using Content.Shared.Administration.Logs;
using Content.Shared.CMU14.AiNuclearWar;
using Content.Shared.Database;
using Content.Shared.Eui;
using Timer = Robust.Shared.Timing.Timer;

namespace Content.Server.CMU14.AiNuclearWar;

public sealed partial class CMUAiHiveEui : BaseEui
{
    [Dependency] private IAdminManager _admin = default!;
    [Dependency] private ISharedAdminLogManager _adminLog = default!;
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

    public override EuiStateBase GetNewState() => _entities.System<CMUAiHiveRuleSystem>().PanelState();

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);
        if (IsShutDown || !_admin.HasAdminFlag(Player, AdminFlags.Admin) || msg is not CMUAiHiveSetMsg set ||
            !_entities.System<CMUAiHiveRuleSystem>().TryChange(set.Setting, set.Value))
            return;

        _adminLog.Add(LogType.Action, LogImpact.High, $"{Player.Name} set the AI hive's {set.Setting} to {set.Value}");
        StateDirty();
    }
}
