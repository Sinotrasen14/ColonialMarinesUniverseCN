using System.Numerics;
using Content.Shared.CMU14.AiNuclearWar;
using Content.Shared.GameTicking;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Timing;

namespace Content.Client.CMU14.AiNuclearWar;

/// <summary>Shows everyone the progress of the AI hive at the top of the tactical map.</summary>
public sealed partial class CMUAiHiveMapSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IResourceCache _resources = default!;

    private static readonly Color Background = Color.Black.WithAlpha(0.6f);
    private static readonly Color Empty = Color.FromHex("#354354");
    private static readonly Color Fill = Color.FromHex("#A347FF");
    private const int FontSize = 11;
    private const float MaxBarWidth = 260;
    private const float BarHeight = 10;

    /// <summary>The server sends every few seconds, and stops once the core is gone.</summary>
    private static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(10);

    private float _progress;
    private TimeSpan _expires;
    private VectorFont? _font;
    private float _fontScale;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<CMUAiHiveProgressEvent>(OnProgress);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _expires = TimeSpan.Zero);
    }

    private void OnProgress(CMUAiHiveProgressEvent ev)
    {
        _progress = ev.Progress;
        _expires = _timing.CurTime + Lifetime;
    }

    /// <summary>Draws the bar at the top middle of a map's <paramref name="box"/>, if there is progress to show.</summary>
    public void DrawMap(DrawingHandleScreen handle, UIBox2 box, float scale)
    {
        if (_timing.CurTime >= _expires)
            return;

        if (_font == null || !MathHelper.CloseTo(_fontScale, scale))
        {
            _font = new VectorFont(_resources.GetResource<FontResource>("/Fonts/NotoSans/NotoSans-Bold.ttf"),
                (int) MathF.Round(FontSize * scale));
            _fontScale = scale;
        }

        var padding = 6 * scale;
        var text = Loc.GetString("cmu-ai-hive-map-progress", ("progress", (int) _progress));
        var textWidth = handle.GetDimensions(_font, text, 1f).X;
        var lineHeight = _font.GetLineHeight(1f);
        var barWidth = MathF.Max(textWidth, MathF.Min(MaxBarWidth * scale, box.Width * 0.6f));
        var size = new Vector2(barWidth + padding * 2, lineHeight + BarHeight * scale + padding * 2.5f);
        var topLeft = new Vector2(box.Left + (box.Width - size.X) / 2, box.Top + 8 * scale);
        handle.DrawRect(UIBox2.FromDimensions(topLeft, size), Background);
        handle.DrawString(_font, topLeft + new Vector2((size.X - textWidth) / 2, padding), text, Color.White);

        var bar = topLeft + new Vector2(padding, padding * 1.5f + lineHeight);
        var height = BarHeight * scale;
        handle.DrawRect(UIBox2.FromDimensions(bar, new Vector2(barWidth, height)), Empty);
        handle.DrawRect(UIBox2.FromDimensions(bar, new Vector2(barWidth * _progress / CMUAiHiveProgress.Max, height)), Fill);
        // Where other castes join.
        foreach (var start in CMUAiHiveProgress.Starts)
        {
            if (start > 0)
                handle.DrawRect(UIBox2.FromDimensions(bar + new Vector2(barWidth * start / CMUAiHiveProgress.Max, 0), new Vector2(scale, height)), Color.White);
        }
    }
}
