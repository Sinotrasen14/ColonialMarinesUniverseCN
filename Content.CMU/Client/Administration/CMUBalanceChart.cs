using System.Globalization;
using System.Numerics;
using Content.Shared.CMU14.NuclearWar;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;

namespace Content.Client.CMU14.Administration;

/// <summary>The balance shift over the round, from -1 at the bottom to 1 at the top: what the score asked for and what was applied.</summary>
public sealed class CMUBalanceChart : Control
{
    public static readonly Color TargetColor = Color.FromHex("#D9A441");
    public static readonly Color AppliedColor = Color.FromHex("#4FC3F7");

    private static readonly Color BackColor = Color.FromHex("#15151A");
    private static readonly Color GridColor = Color.FromHex("#3D4059");
    private static readonly Color TextColor = Color.FromHex("#9AA0B4");

    /// <summary>Early in the round the line shouldn't stretch across the whole chart.</summary>
    private const float MinMinutes = 10;

    private readonly Font _font;
    private List<CMUBalanceSample> _samples = new();

    public CMUBalanceChart()
    {
        var font = IoCManager.Resolve<IResourceCache>()
            .GetResource<FontResource>("/EngineFonts/NotoSans/NotoSansMono-Regular.ttf");
        _font = new VectorFont(font, 9);
        RectClipContent = true;
        MinSize = new Vector2(400, 170);
        HorizontalExpand = true;
        VerticalExpand = true;
    }

    public void SetData(List<CMUBalanceSample> samples) => _samples = samples;

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        var size = PixelSize;
        var scale = UIScale;
        var plot = new UIBox2(40 * scale, 8 * scale, size.X - 10 * scale, size.Y - 20 * scale);
        handle.DrawRect(new UIBox2(Vector2.Zero, size), BackColor);

        for (var i = -2; i <= 2; i++)
        {
            var value = i / 2f;
            var y = Y(value);
            handle.DrawLine(new Vector2(plot.Left, y), new Vector2(plot.Right, y), i == 0 ? TextColor : GridColor);
            handle.DrawString(_font, new Vector2(4 * scale, y - 7 * scale),
                value.ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture), TextColor);
        }

        if (_samples.Count == 0)
            return;

        var start = _samples[0].Minute;
        var span = MathF.Max(MinMinutes, _samples[^1].Minute - start);
        for (var i = 0; i <= 2; i++)
        {
            var minute = start + span * i / 2;
            var text = $"{(int) minute}m";
            var width = handle.GetDimensions(_font, text, 1).X;
            handle.DrawString(_font, new Vector2(X(minute) - width * i / 2, plot.Bottom + 3 * scale), text, TextColor);
        }

        for (var i = 1; i < _samples.Count; i++)
        {
            var (from, to) = (_samples[i - 1], _samples[i]);
            handle.DrawLine(Point(from.Minute, from.Target), Point(to.Minute, to.Target), TargetColor);
            var (a, b) = (Point(from.Minute, from.Applied), Point(to.Minute, to.Applied));
            handle.DrawLine(a, b, AppliedColor);
            handle.DrawLine(a + Vector2.UnitY, b + Vector2.UnitY, AppliedColor);
        }

        var last = _samples[^1];
        handle.DrawCircle(Point(last.Minute, last.Target), 3 * scale, TargetColor);
        handle.DrawCircle(Point(last.Minute, last.Applied), 3 * scale, AppliedColor);
        return;

        float X(float minute) => plot.Left + (minute - start) / span * plot.Width;
        float Y(float value) => plot.Top + (1 - value) / 2 * plot.Height;
        Vector2 Point(float minute, float value) => new(X(minute), Y(value));
    }
}
