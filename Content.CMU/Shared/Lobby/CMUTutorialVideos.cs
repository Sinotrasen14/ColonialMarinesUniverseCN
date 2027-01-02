using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;
using Robust.Shared.Serialization;

namespace Content.Shared.CMU14.Lobby;

/// <summary>A Bilibili video shown in the lobby.</summary>
/// <param name="Id">The BV id.</param>
/// <param name="Cover">The encoded cover image; empty if there is none.</param>
/// <param name="Icon">The tactical map icon an admin chose; empty to go by the title.</param>
[Serializable, NetSerializable]
public sealed record CMUTutorialVideo(string Id, string Title, byte[] Cover, string Icon = "")
{
    private static readonly Regex IdRegex = new("BV[0-9A-Za-z]{10}");

    /// <summary>Always built from the id, so that a client never opens an address the server made up.</summary>
    public string Url => $"https://www.bilibili.com/video/{Id}";

    /// <summary>The state in map_blips.rsi, or null for none.</summary>
    public string? ShownIcon => string.IsNullOrEmpty(Icon) ? CMUTutorialVideoIcons.Guess(Title) : Icon;

    /// <summary>Finds the BV id in a link, or in the bare id.</summary>
    public static bool TryParseId(string text, [NotNullWhen(true)] out string? id)
    {
        var match = IdRegex.Match(text);
        id = match.Success ? match.Value : null;
        return match.Success;
    }
}

/// <summary>Every tutorial video, in the order they are shown.</summary>
[Serializable, NetSerializable]
public sealed class CMUTutorialVideosEvent(List<CMUTutorialVideo> videos) : EntityEventArgs
{
    public List<CMUTutorialVideo> Videos { get; } = videos;
}
