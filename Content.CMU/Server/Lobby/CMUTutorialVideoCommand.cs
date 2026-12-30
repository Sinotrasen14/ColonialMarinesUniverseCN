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

    public override string Command => "cmuvideo";

    public override async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        switch (args)
        {
            case ["list"]:
                List(shell);
                return;
            case ["remove", var target]:
                Remove(shell, target);
                return;
            case ["add", _, ..] when args.Length <= 4:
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

        var coverUrl = args.ElementAtOrDefault(3);
        if (!string.IsNullOrWhiteSpace(coverUrl) &&
            (!Uri.TryCreate(coverUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps))
        {
            shell.WriteError(Loc.GetString("cmu-tutorial-video-bad-cover"));
            return;
        }

        shell.WriteLine(Loc.GetString("cmu-tutorial-video-fetching", ("id", id)));
        var video = await _videos.Add(id, args.ElementAtOrDefault(2), coverUrl);
        if (video == null)
        {
            shell.WriteError(Loc.GetString("cmu-tutorial-video-full", ("max", CMUTutorialVideoSystem.MaxVideos)));
            return;
        }

        shell.WriteLine(Loc.GetString("cmu-tutorial-video-added", ("id", id), ("title", video.Title)));
        if (video.Cover.Length == 0)
            shell.WriteError(Loc.GetString("cmu-tutorial-video-no-cover"));
    }

    private void List(IConsoleShell shell)
    {
        if (_videos.Videos.Count == 0)
            shell.WriteLine(Loc.GetString("cmu-tutorial-video-none"));

        for (var i = 0; i < _videos.Videos.Count; i++)
        {
            var video = _videos.Videos[i];
            shell.WriteLine($"{i + 1}. {video.Id} {video.Title}");
        }
    }

    /// <param name="target">The video's number in the list, its id or its link.</param>
    private void Remove(IConsoleShell shell, string target)
    {
        string? id;
        if (int.TryParse(target, out var number))
            id = _videos.Videos.ElementAtOrDefault(number - 1)?.Id;
        else
            CMUTutorialVideo.TryParseId(target, out id);

        if (id != null && _videos.Remove(id))
            shell.WriteLine(Loc.GetString("cmu-tutorial-video-removed", ("id", id)));
        else
            shell.WriteError(Loc.GetString("cmu-tutorial-video-not-found", ("target", target)));
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args) => args.Length switch
    {
        1 => CompletionResult.FromOptions(["add", "remove", "list"]),
        2 when args[0] == "add" => CompletionResult.FromHint(Loc.GetString("cmu-tutorial-video-hint-link")),
        2 when args[0] == "remove" => CompletionResult.FromOptions(
            _videos.Videos.Select(v => new CompletionOption(v.Id, v.Title))),
        3 when args[0] == "add" => CompletionResult.FromHint(Loc.GetString("cmu-tutorial-video-hint-title")),
        4 when args[0] == "add" => CompletionResult.FromHint(Loc.GetString("cmu-tutorial-video-hint-cover")),
        _ => CompletionResult.Empty,
    };
}
