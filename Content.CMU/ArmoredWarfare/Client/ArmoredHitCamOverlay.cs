using System.Numerics;
using Content.Shared._RMC14.Vehicle;
using Content.Shared.CMU14.ArmoredWarfare;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Enums;
using Robust.Shared.Timing;

namespace Content.Client.CMU14.ArmoredWarfare;

/// <summary>
///     The hit camera on the left of the screen: the struck tank drawn to scale with its front up, the shell's path
///     coming in from the panel's edge, then a red mark for a penetration, orange for marginal penetration,
///     grey when the armor stopped the round, or the bounce for a ricochet.
/// </summary>
public sealed class ArmoredHitCamOverlay : Overlay
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IEyeManager _eye = default!;

    private static readonly Color Panel = new(0.05f, 0.07f, 0.09f, 0.78f);
    private static readonly Color Border = Color.White.WithAlpha(0.25f);
    private static readonly Color HullFill = new(0.32f, 0.36f, 0.34f);
    private static readonly Color HullEdge = Color.White.WithAlpha(0.6f);
    private static readonly Color FrontEdge = Color.White;
    private static readonly Color Shell = Color.FromHex("#FFE08A");
    private static readonly Color HitMark = Color.FromHex("#FF3B3B");
    private static readonly Color MarginalMark = Color.FromHex("#FF9B42");
    private static readonly Color RicochetText = Color.FromHex("#FFC24D");
    private static readonly Color StoppedMark = Color.FromHex("#C8CDD2");

    private const float Size = 240f;
    private const float Margin = 24f;
    private const float Inset = 16f;
    private const float TitleHeight = 22f;
    private const float InSeconds = 0.35f;
    private const float OutSeconds = 0.35f;
    private const float ShowSeconds = 3f;
    private const float FadeSeconds = 0.6f;

    private readonly Font _font;
    private CMUArmoredHitReportEvent? _report;
    private TimeSpan _shown;

    public override OverlaySpace Space => OverlaySpace.ScreenSpace;

    public ArmoredHitCamOverlay()
    {
        IoCManager.InjectDependencies(this);
        var cache = IoCManager.Resolve<IResourceCache>();
        _font = new VectorFont(cache.GetResource<FontResource>("/Fonts/NotoSans/NotoSans-Bold.ttf"), 12);
    }

    public void Show(CMUArmoredHitReportEvent report)
    {
        _report = report;
        _shown = _timing.RealTime;
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return _report != null && (_timing.RealTime - _shown).TotalSeconds < ShowSeconds;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (_report is not { } report)
            return;

        var handle = args.ScreenHandle;
        var age = (float) (_timing.RealTime - _shown).TotalSeconds;
        var alpha = Math.Clamp((ShowSeconds - age) / FadeSeconds, 0f, 1f);

        // Anchor to the view's centre, which the eye places reliably, and keep the panel on screen.
        var center = _eye.WorldToScreen(_eye.CurrentEye.Position.Position);
        var left = MathF.Max(center.X - args.ViewportBounds.Width / 2f + Margin, Margin);
        var top = MathF.Max(center.Y - Size / 2, Margin);
        var panel = UIBox2.FromDimensions(new Vector2(left, top), new Vector2(Size));
        handle.DrawRect(panel, Panel.WithAlpha(Panel.A * alpha));
        handle.DrawRect(panel, Border.WithAlpha(Border.A * alpha), false);

        var (result, tint) = report.Missed ? ("cmu-armored-hitcam-missed", StoppedMark)
            : report.Ricochet ? ("cmu-armored-hitcam-ricochet", RicochetText)
            : report.Stopped ? ("cmu-armored-hitcam-stopped", StoppedMark)
            : report.Marginal ? ("cmu-armored-hitcam-marginal", MarginalMark)
            : ("cmu-armored-hitcam-hit", HitMark);
        var title = Loc.GetString("cmu-armored-hitcam-title",
            ("zone", Loc.GetString(ArmoredHeights.LocId(report.Zone))), ("result", Loc.GetString(result)));
        handle.DrawString(_font, panel.TopLeft + new Vector2(Inset, 4f), title, tint.WithAlpha(alpha));

        var area = new UIBox2(panel.Left + Inset, panel.Top + Inset + TitleHeight, panel.Right - Inset,
            panel.Bottom - Inset);
        var hull = report.Hull;
        var scale = MathF.Min(area.Width, area.Height) * 0.5f / MathF.Max(MathF.Max(hull.Width, hull.Height), 0.01f);

        // The struck tank faces local -Y; turn it to face up without mirroring it.
        Vector2 Point(Vector2 local) => area.Center + new Vector2(-(local.X - hull.Center.X), local.Y - hull.Center.Y) * scale;
        Vector2 Direction(Vector2 local) => local.LengthSquared() > 0.0001f
            ? Vector2.Normalize(new Vector2(-local.X, local.Y))
            : Vector2.Zero;

        var a = Point(hull.BottomLeft);
        var b = Point(hull.TopRight);
        var box = new UIBox2(Vector2.Min(a, b), Vector2.Max(a, b));
        handle.DrawRect(box, HullFill.WithAlpha(alpha));
        handle.DrawRect(box, HullEdge.WithAlpha(alpha), false);
        Thick(handle, box.TopLeft, box.TopRight, FrontEdge.WithAlpha(alpha), 3);

        // The turret, turned as it was when struck: its square with a pointed nose, and the barrel from the nose.
        if (report.TurretHalf > 0f)
        {
            var half = report.TurretHalf;
            Vector2 Turret(Vector2 local) => Point(hull.Center + report.Turret.RotateVec(local));
            var outline = ArmoredShapes.TurretOutline(half, report.TurretFrontAngle);
            var edge = (report.Zone == VehicleHitZone.Upper ? FrontEdge : HullEdge).WithAlpha(alpha);
            for (var i = 0; i < outline.Length; i++)
            {
                Thick(handle, Turret(outline[i]), Turret(outline[(i + 1) % outline.Length]), edge, 2);
            }

            Thick(handle, Turret(outline[0]), Turret(outline[0] + new Vector2(0, -half * 1.4f)), edge, 2);
        }

        var impact = Point(report.Impact);
        var heading = Direction(report.Direction);
        if (heading == Vector2.Zero)
            return;

        var start = ToEdge(area, impact, -heading);
        var inbound = Math.Clamp(age / InSeconds, 0f, 1f);
        Thick(handle, start, Vector2.Lerp(start, impact, inbound), Shell.WithAlpha(alpha), 2);
        if (inbound < 1f)
            return;

        // A miss flies straight on: with no normal, the bounce below is its own heading.
        if (!report.Ricochet && !report.Missed)
        {
            handle.DrawCircle(impact, 5f, tint.WithAlpha(alpha));
            return;
        }

        var normal = Direction(report.Normal);
        var bounce = heading - 2 * Vector2.Dot(heading, normal) * normal;
        var end = ToEdge(area, impact, bounce);
        var outbound = Math.Clamp((age - InSeconds) / OutSeconds, 0f, 1f);
        Thick(handle, impact, Vector2.Lerp(impact, end, outbound), Shell.WithAlpha(alpha), 2);
    }

    /// <summary>Where a ray from <paramref name="from"/> along <paramref name="direction"/> leaves the box.</summary>
    private static Vector2 ToEdge(UIBox2 box, Vector2 from, Vector2 direction)
    {
        var distance = float.PositiveInfinity;
        if (direction.X > 0.0001f)
            distance = MathF.Min(distance, (box.Right - from.X) / direction.X);
        else if (direction.X < -0.0001f)
            distance = MathF.Min(distance, (box.Left - from.X) / direction.X);

        if (direction.Y > 0.0001f)
            distance = MathF.Min(distance, (box.Bottom - from.Y) / direction.Y);
        else if (direction.Y < -0.0001f)
            distance = MathF.Min(distance, (box.Top - from.Y) / direction.Y);

        return float.IsFinite(distance) ? from + direction * MathF.Max(distance, 0f) : from;
    }

    private static void Thick(DrawingHandleScreen handle, Vector2 from, Vector2 to, Color color, int width)
    {
        var along = to - from;
        if (along.LengthSquared() < 0.0001f)
            return;

        var side = Vector2.Normalize(new Vector2(-along.Y, along.X));
        for (var i = 0; i < width; i++)
        {
            var offset = side * (i - (width - 1) / 2f);
            handle.DrawLine(from + offset, to + offset, color);
        }
    }
}

public sealed class ArmoredHitCamSystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlays = default!;

    private ArmoredHitCamOverlay _overlay = default!;

    public override void Initialize()
    {
        _overlay = new ArmoredHitCamOverlay();
        _overlays.AddOverlay(_overlay);
        SubscribeNetworkEvent<CMUArmoredHitReportEvent>(ev => _overlay.Show(ev));
    }

    public override void Shutdown()
    {
        _overlays.RemoveOverlay(_overlay);
    }
}
