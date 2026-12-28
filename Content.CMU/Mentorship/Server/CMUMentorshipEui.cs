using System.Threading;
using Content.Server.Administration;
using Content.Server.Administration.Logs;
using Content.Server.Administration.Managers;
using Content.Server.EUI;
using Content.Shared.Administration;
using Content.Shared.CMU14.Mentorship;
using Content.Shared.Database;
using Content.Shared.Eui;
using Timer = Robust.Shared.Timing.Timer;

namespace Content.Server.CMU14.Mentorship;

/// <summary>Lists the mentors and apprentices to admins, who can break up pairs and sign players off.</summary>
public sealed partial class CMUMentorshipEui : BaseEui
{
    [Dependency] private IAdminManager _admin = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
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

    public override EuiStateBase GetNewState() =>
        new CMUMentorshipEuiState(_entities.System<CMUMentorshipSystem>().GetEntries());

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);
        if (msg is not CMUMentorshipRemoveMsg remove || !_admin.HasAdminFlag(Player, AdminFlags.Admin))
            return;

        var mentorship = _entities.System<CMUMentorshipSystem>();
        var name = mentorship.GetSignedUpName(remove.User);
        if (!mentorship.TryRemove(remove.User, remove.SignOff))
            return;

        var action = remove.SignOff ? "signed off" : "unpaired";
        _adminLog.Add(LogType.Action, LogImpact.Medium, $"{Player.Name} {action} {name} in the mentor list");
        StateDirty();
    }
}
