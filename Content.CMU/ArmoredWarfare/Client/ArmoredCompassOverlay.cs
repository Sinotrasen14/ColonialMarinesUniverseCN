using System.Numerics;
using Content.Shared._RMC14.Vehicle;
using Content.Shared.CMU14.ArmoredWarfare;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Shared.Enums;

namespace Content.Client.CMU14.ArmoredWarfare;

/// <summary>
///     The bearing ring every tank crew post shares: map north at 0°, clockwise, drawn around the middle of
///     the view, with a marker on the direction this post is looking. A gunner also gets the spread circle
///     around the point the barrel is laid on.
/// </summary>
public sealed class ArmoredCompassOverlay : Overlay
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IPlayerManager _player = default!;

    private static readonly Color Ring = Color.White.WithAlpha(0.35f);
    private static readonly Color Tick = Color.White.WithAlpha(0.55f);
    private static readonly Color Marker = Color.FromHex("#FFC24D");
    private static readonly Color SpreadRing = Color.FromHex("#FFC24D").WithAlpha(0.8f);

    private readonly SharedTransformSystem _transform;
    private readonly ArmoredLookSystem _look;
    private readonly ArmoredGunnerSystem _gunners;
    private readonly Font _font;

    public override OverlaySpace Space => OverlaySpace.ScreenSpace;

    public ArmoredCompassOverlay()
    {
        IoCManager.InjectDependencies(this);
        _transform = _entities.System<SharedTransformSystem>();
        _look = _entities.System<ArmoredLookSystem>();
        _gunners = _entities.System<ArmoredGunnerSystem>();
        var cache = IoCManager.Resolve<IResourceCache>();
        _font = new VectorFont(cache.GetResource<FontResource>("/Fonts/NotoSans/NotoSans-Bold.ttf"), 10);
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return _player.LocalEntity is { } local &&
               _entities.TryGetComponent(local, out CMUArmoredCrewViewComponent? view) &&
               _entities.EntityExists(view.Vehicle);
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (_player.LocalEntity is not { } local ||
            !_entities.TryGetComponent(local, out CMUArmoredCrewViewComponent? view) ||
            view.Vehicle is not { } vehicle)
            return;

        var handle = args.ScreenHandle;
        var eyePosition = _eye.CurrentEye.Position.Position;
        var center = _eye.WorldToScreen(eyePosition);
        var radius = MathF.Min(args.ViewportBounds.Width, args.ViewportBounds.Height) * 0.18f;

        // Measure screen directions through the eye so a rotated or zoomed view still points true.
        Vector2 ScreenDirection(Vector2 world)
        {
            var delta = _eye.WorldToScreen(eyePosition + world) - center;
            return delta.LengthSquared() > 0.0001f ? Vector2.Normalize(delta) : new Vector2(0, -1);
        }

        handle.DrawCircle(center, radius, Ring, false);
        for (var bearing = 0; bearing < 360; bearing += 15)
        {
            var direction = ScreenDirection(WorldDirection(bearing));
            var length = bearing % 90 == 0 ? 10f : bearing % 45 == 0 ? 7f : 4f;
            handle.DrawLine(center + direction * radius, center + direction * (radius - length), Tick);
            if (bearing % 90 == 0)
                DrawCentered(handle, center + direction * (radius + 12f), bearing.ToString(), Tick);
        }

        if (_entities.TryGetComponent(local, out CMUCommanderSupportComponent? support) &&
            support.ObservationVehicle == vehicle)
        {
            var points = Loc.GetString("cmu-armored-support-points",
                ("points", $"{support.Points / 2f:0.0}"),
                ("max", $"{CommanderSupportRules.MaxPoints / 2f:0.0}"));
            DrawCentered(handle, center + new Vector2(0, radius + 60f), points, Marker);
        }

        if (!_look.TryGetLook(local, out var post, out _, out var look))
            return;

        var marker = ScreenDirection(look);
        var side = new Vector2(-marker.Y, marker.X);
        for (var offset = -1; offset <= 1; offset++)
        {
            handle.DrawLine(center + marker * (radius - 14f) + side * offset,
                center + marker * (radius + 4f) + side * offset, Marker);
        }

        var label = $"{MathF.Round(ArmoredRules.Bearing(look)) % 360:000}°";
        DrawCentered(handle, center + marker * (radius - 28f), label, Marker);

        if (post == ArmoredPost.Gunner && _entities.TryGetComponent(local, out CMUArmoredGunnerComponent? gunner))
            DrawSpread(handle, center, radius, gunner, vehicle);
    }

    /// <summary>
    ///     The spread circle sits where the barrel is laid at the cursor's range; its radius is the spread
    ///     half-angle at that range, the same value the server scatters the shot by.
    /// </summary>
    private void DrawSpread(DrawingHandleScreen handle, Vector2 center, float compassRadius,
        CMUArmoredGunnerComponent gunner, EntityUid vehicle)
    {
        if (_look.MainTurret(vehicle) is not { } turret || _look.MouseFrom(vehicle) is not { } toMouse)
            return;

        var origin = _transform.GetMapCoordinates(vehicle);
        var range = toMouse.Length();
        var barrel = (_transform.GetWorldRotation(vehicle) + turret.WorldRotation).ToWorldVec();
        var laid = origin.Position + barrel * range;
        var spread = MathHelper.DegreesToRadians(_gunners.Spread(gunner, vehicle));
        var side = new Vector2(-barrel.Y, barrel.X) * range * MathF.Tan(spread);

        var laidScreen = _eye.WorldToScreen(laid);
        var screenRadius = MathF.Max((_eye.WorldToScreen(laid + side) - laidScreen).Length(), 3f);
        handle.DrawCircle(laidScreen, screenRadius, SpreadRing, false);
        handle.DrawCircle(laidScreen, 1.5f, SpreadRing);

        var aim = _gunners.AimFraction(gunner);
        if (aim > 0f)
        {
            var text = Loc.GetString("cmu-armored-aiming") + (aim < 1f ? $" {aim * 100:0}%" : string.Empty);
            DrawCentered(handle, center + new Vector2(0, compassRadius + 28f), text, Marker);
        }

        var height = Loc.GetString("cmu-armored-aim-height",
            ("height", Loc.GetString(ArmoredHeights.LocId(gunner.AimHeight))));
        DrawCentered(handle, center + new Vector2(0, compassRadius + 44f), height, Marker);
    }

    private static Vector2 WorldDirection(float bearing)
    {
        var radians = MathHelper.DegreesToRadians(bearing);
        return new Vector2(MathF.Sin(radians), MathF.Cos(radians));
    }

    private void DrawCentered(DrawingHandleScreen handle, Vector2 position, string text, Color color)
    {
        var size = handle.GetDimensions(_font, text, 1f);
        handle.DrawString(_font, position - size / 2, text, color);
    }
}
