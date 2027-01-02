using System.Linq;
using Content.Server.Administration;
using Content.Shared.Administration;
using Content.Shared.CMU14.Lobby;
using Robust.Shared.Console;

namespace Content.Server.CMU14.Lobby;

[AdminCommand(AdminFlags.Admin)]
public sealed partial class CMUTutorialVideoCommand : LocalizedEntityCommands
{
    [Dependency] private CMUTutorialVideoSystem _videos = default!;

    /// <summary>Goes back to the icon for the job in the title.</summary>
    private const string AutoIcon = "auto";

    public override string Command => "cmuvideo";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        switch (args)
        {
            case ["list"]:
                List(shell);
                return;
            case ["remove", var target]:
                Remove(shell, target);
                return;
            case ["icon", var target, var icon]:
                SetIcon(shell, target, icon);
                return;
            case ["add", _]:
                break;
            default:
                shell.WriteError(Help);
                return;
        }

        if (!CMUTutorialVideo.TryParseId(args[1], out var id))
        {
            shell.WriteError(Loc.GetString("cmu-tutorial-video-bad-link", ("link", args[1])));
            return;
        }

        var video = _videos.Add(id);
        if (video == null)
        {
            shell.WriteError(Loc.GetString("cmu-tutorial-video-full", ("max", CMUTutorialVideoSystem.MaxVideos)));
            return;
        }

        shell.WriteLine(Loc.GetString("cmu-tutorial-video-added", ("id", id), ("title", video.Title)));
        if (video.Cover.Length == 0)
            shell.WriteError(Loc.GetString("cmu-tutorial-video-no-cover", ("folder", _videos.CoverFolder), ("id", id)));
    }

    private void List(IConsoleShell shell)
    {
        if (_videos.Videos.Count == 0)
            shell.WriteLine(Loc.GetString("cmu-tutorial-video-none"));

        for (var i = 0; i < _videos.Videos.Count; i++)
        {
            var video = _videos.Videos[i];
            shell.WriteLine($"{i + 1}. {video.Id} [{video.ShownIcon ?? "-"}] {video.Title}");
        }
    }

    /// <param name="target">The video's number in the list, its id or its link.</param>
    private string? FindId(string target)
    {
        if (int.TryParse(target, out var number))
            return _videos.Videos.ElementAtOrDefault(number - 1)?.Id;

        CMUTutorialVideo.TryParseId(target, out var id);
        return id;
    }

    private void SetIcon(IConsoleShell shell, string target, string icon)
    {
        // The server does not have the textures. Clients show a dot for an icon that does not exist.
        if (FindId(target) is { } id && _videos.SetIcon(id, icon == AutoIcon ? string.Empty : icon))
            shell.WriteLine(Loc.GetString("cmu-tutorial-video-icon-set", ("id", id), ("icon", icon)));
        else
            shell.WriteError(Loc.GetString("cmu-tutorial-video-not-found", ("target", target)));
    }

    private void Remove(IConsoleShell shell, string target)
    {
        var id = FindId(target);
        if (id != null && _videos.Remove(id))
            shell.WriteLine(Loc.GetString("cmu-tutorial-video-removed", ("id", id)));
        else
            shell.WriteError(Loc.GetString("cmu-tutorial-video-not-found", ("target", target)));
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args) => args.Length switch
    {
        1 => CompletionResult.FromOptions(["add", "remove", "icon", "list"]),
        2 when args[0] == "add" => CompletionResult.FromHint(Loc.GetString("cmu-tutorial-video-hint-link")),
        2 when args[0] is "remove" or "icon" => CompletionResult.FromOptions(
            _videos.Videos.Select(v => new CompletionOption(v.Id, v.Title))),
        3 when args[0] == "icon" => CompletionResult.FromOptions(CMUTutorialVideoIcons.Known.Prepend(AutoIcon)),
        _ => CompletionResult.Empty,
    };
}
