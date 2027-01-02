using Content.Server.Administration;
using Content.Server.Administration.Logs;
using Content.Shared.Administration;
using Content.Shared.Database;
using Robust.Server.Player;
using Robust.Shared.Console;

namespace Content.Server.CMU14.Mentorship;

/// <summary>Pairs a mentor with an apprentice, such as two who parted by accident.</summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class CMUMentorBindCommand : LocalizedCommands
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPlayerManager _players = default!;

    public override string Command => "cmumentorbind";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length != 2)
        {
            shell.WriteError(Help);
            return;
        }

        if (!_players.TryGetSessionByUsername(args[0], out var mentor) ||
            !_players.TryGetSessionByUsername(args[1], out var apprentice))
        {
            shell.WriteError(Loc.GetString("cmu-mentor-bind-" + CMUMentorBindResult.Offline));
            return;
        }

        var result = _entities.System<CMUMentorshipSystem>().TryBind(mentor.UserId, apprentice.UserId);
        var text = Loc.GetString("cmu-mentor-bind-" + result);
        if (result != CMUMentorBindResult.Bound)
        {
            shell.WriteError(text);
            return;
        }

        shell.WriteLine(text);
        _adminLog.Add(LogType.Action, LogImpact.Medium,
            $"{shell.Player?.Name ?? "Server"} paired mentor {mentor.Name} with apprentice {apprentice.Name}");
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args) => args.Length switch
    {
        1 => CompletionResult.FromHintOptions(CompletionHelper.SessionNames(), Loc.GetString("cmu-mentor-admin-role-Mentor")),
        2 => CompletionResult.FromHintOptions(CompletionHelper.SessionNames(), Loc.GetString("cmu-mentor-admin-role-Apprentice")),
        _ => CompletionResult.Empty,
    };
}
