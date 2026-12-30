using Content.Shared.CMU14.Lobby;
using Robust.Client.UserInterface;
using Robust.Client.WebView;

namespace Content.Client.CMU14.Lobby;

/// <summary>Plays a video in Bilibili's embedded player.</summary>
public static class CMUBilibiliPlayer
{
    private const string PlayerHost = "player.bilibili.com";
    private const string SiteSuffix = ".bilibili.com";

    /// <summary>The video plays for as long as the control is in the UI tree.</summary>
    public static Control Create(CMUTutorialVideo video)
    {
        var view = new WebViewControl
        {
            Url = $"https://{PlayerHost}/player.html?isOutside=true&bvid={video.Id}&autoplay=1&danmaku=0",
        };
        view.AddBeforeBrowseHandler(OnBeforeBrowse);
        return view;
    }

    /// <summary>
    ///     Keeps the view on the player. It may move around the site by itself, but links pressed in it would turn the
    ///     lobby into a web browser.
    /// </summary>
    private static void OnBeforeBrowse(IBeforeBrowseContext context)
    {
        if (!Uri.TryCreate(context.Url, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps ||
            !uri.Host.EndsWith(SiteSuffix, StringComparison.OrdinalIgnoreCase) ||
            context.UserGesture && !uri.Host.Equals(PlayerHost, StringComparison.OrdinalIgnoreCase))
            context.DoCancel();
    }
}
