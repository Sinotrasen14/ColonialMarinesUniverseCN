using System.Threading;
using Content.Server.Administration;
using Content.Server.Administration.Logs;
using Content.Server.Administration.Managers;
using Content.Server.Chat.Managers;
using Content.Server.EUI;
using Content.Shared.Administration;
using Content.Shared.CMU14.Mentorship;
using Content.Shared.Database;
using Content.Shared.Eui;
using Timer = Robust.Shared.Timing.Timer;

namespace Content.Server.CMU14.Mentorship;

/// <summary>Lists the mentors and apprentices to admins, who can make and break up pairs and sign players up or off.</summary>
public sealed partial class CMUMentorshipEui : BaseEui
{
    [Dependency] private IAdminManager _admin = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IChatManager _chat = default!;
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
        if (!_admin.HasAdminFlag(Player, AdminFlags.Admin))
            return;

        var mentorship = _entities.System<CMUMentorshipSystem>();
        if (msg is CMUMentorshipAssignMsg assign && mentorship.TryAssign(assign.User, assign.Role, assign.Types))
        {
            _adminLog.Add(LogType.Action, LogImpact.Medium,
                $"{Player.Name} signed {mentorship.GetSignedUpName(assign.User)} up as {assign.Role} in the mentor list");
            StateDirty();
            return;
        }

        if (msg is CMUMentorshipBindMsg bind)
        {
            var result = mentorship.TryBind(bind.Mentor, bind.Apprentice);
            _chat.DispatchServerMessage(Player, Loc.GetString("cmu-mentor-bind-" + result));
            if (result != CMUMentorBindResult.Bound)
                return;

            _adminLog.Add(LogType.Action, LogImpact.Medium,
                $"{Player.Name} paired mentor {mentorship.GetSignedUpName(bind.Mentor)} with apprentice {mentorship.GetSignedUpName(bind.Apprentice)}");
            StateDirty();
            return;
        }

        if (msg is not CMUMentorshipRemoveMsg remove)
            return;

        var name = mentorship.GetSignedUpName(remove.User);
        if (!mentorship.TryRemove(remove.User, remove.SignOff))
            return;

        var action = remove.SignOff ? "signed off" : "unpaired";
        _adminLog.Add(LogType.Action, LogImpact.Medium, $"{Player.Name} {action} {name} in the mentor list");
        StateDirty();
    }
}
