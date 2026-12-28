using System.Numerics;
using Content.Client.CMU14.ZLevels.Core;
using Content.Shared._RMC14.Admin.AdminGhost;
using Content.Shared.CMU14.Weather;
using Content.Shared.Ghost.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.StatusEffectNew;
using Content.Shared.Weather;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client.CMU14.Weather;

/// <summary>
///     CM's fullscreen weather obstruction: a dark vignette closes in on a living mob
///     standing out in heavy weather. It follows the weather's own fade in and out.
/// </summary>
public sealed class CMUWeatherFullscreenOverlay : Overlay
{
    private const float FadeInPerSecond = 1.8f;
    private const float FadeOutPerSecond = 2.4f;

    private readonly IEntityManager _entity;
    private readonly IPlayerManager _player;
    private readonly IGameTiming _timing;
    private readonly CMUWeatherSystem _cmuWeather;
    private readonly SharedWeatherSystem _weather;
    private readonly StatusEffectsSystem _statusEffects;
    private readonly ShaderInstance _shader;

    private CMUWeatherScreenOverlay _drawOverlay = CMUWeatherScreenOverlay.None;
    private Vector2 _drawClearHalfSize;
    private Vector2 _drawFullHalfSize;
    private float _drawAlpha;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    public CMUWeatherFullscreenOverlay(IEntityManager entity, IPlayerManager player, IGameTiming timing, IPrototypeManager prototypes)
    {
        _entity = entity;
        _player = player;
        _timing = timing;
        _cmuWeather = entity.System<CMUWeatherSystem>();
        _weather = entity.System<SharedWeatherSystem>();
        _statusEffects = entity.System<StatusEffectsSystem>();
        _shader = prototypes.Index<ShaderPrototype>("CMUWeatherPersonalOverlay").InstanceUnique();
        // Above night vision and xeno world-info overlays, so weather limits those too.
        ZIndex = 3;
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        // Lower floors, cameras and other viewports must not draw the vignette or advance its fade.
        if (!_entity.TryGetComponent(_player.LocalEntity, out EyeComponent? eye) ||
            !args.Viewport.Eye.IsPlayerView(eye.Eye))
        {
            return false;
        }

        var targetAlpha = 0f;
        var hasTarget = TryGetOverlay(args, out var overlay, out var alpha, out var clearHalfSize, out var fullHalfSize);
        if (hasTarget)
        {
            targetAlpha = alpha;
            _drawOverlay = overlay;
            _drawClearHalfSize = clearHalfSize;
            _drawFullHalfSize = fullHalfSize;
        }

        var frameTime = (float) _timing.FrameTime.TotalSeconds;
        var fadeSpeed = targetAlpha > _drawAlpha ? FadeInPerSecond : FadeOutPerSecond;
        _drawAlpha += Math.Clamp(targetAlpha - _drawAlpha, -fadeSpeed * frameTime, fadeSpeed * frameTime);

        if (_drawAlpha <= 0.005f)
        {
            _drawAlpha = 0f;
            if (!hasTarget)
                _drawOverlay = CMUWeatherScreenOverlay.None;
        }

        return _drawOverlay != CMUWeatherScreenOverlay.None && _drawAlpha > 0f;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        _shader.SetParameter("clearHalfSize", _drawClearHalfSize);
        _shader.SetParameter("fullHalfSize", _drawFullHalfSize);
        _shader.SetParameter("overlayAlpha", _drawAlpha);

        args.WorldHandle.UseShader(_shader);
        args.WorldHandle.DrawRect(args.WorldAABB, Color.White);
        args.WorldHandle.UseShader(null);
    }

    private bool TryGetOverlay(
        in OverlayDrawArgs args,
        out CMUWeatherScreenOverlay overlay,
        out float alpha,
        out Vector2 clearHalfSize,
        out Vector2 fullHalfSize)
    {
        overlay = CMUWeatherScreenOverlay.None;
        alpha = 0f;
        clearHalfSize = default;
        fullHalfSize = default;

        // Only the local living mob, and not while its eye is watching another map. The eye's own map is
        // compared because looking up a floor draws the final pass on the map above.
        if (_player.LocalEntity is not { } player ||
            _entity.HasComponent<GhostComponent>(player) ||
            _entity.HasComponent<RMCAdminGhostComponent>(player) ||
            !_entity.HasComponent<MobStateComponent>(player) ||
            !_entity.TryGetComponent(player, out TransformComponent? xform) ||
            !_entity.TryGetComponent(player, out EyeComponent? eye) ||
            xform.MapUid is not { } mapUid ||
            xform.MapID != eye.Eye.Position.MapId)
        {
            return false;
        }

        // CMU14: the cycle sits on the ground map, so this covers every floor of a z-network.
        if (!_cmuWeather.TryGetCurrentScreenOverlay(xform.MapID, out overlay) ||
            !_cmuWeather.IsWeatherExposed(player))
        {
            return false;
        }

        var viewport = args.ViewportBounds;
        (clearHalfSize, fullHalfSize) = GetOverlayHalfSizes(overlay, viewport.Width, viewport.Height);
        alpha = GetWeatherAlpha(mapUid);
        return alpha > 0f &&
               clearHalfSize.X > 0f &&
               clearHalfSize.Y > 0f &&
               fullHalfSize.X > clearHalfSize.X &&
               fullHalfSize.Y > clearHalfSize.Y;
    }

    /// <summary>
    ///     The strongest weather on the map, 0 to 1, following its fade in and out.
    /// </summary>
    private float GetWeatherAlpha(EntityUid mapUid)
    {
        if (!_statusEffects.TryEffectsWithComp<WeatherStatusEffectComponent>(mapUid, out var effects))
            return 0f;

        var alpha = 0f;
        foreach (var effect in effects)
        {
            alpha = MathF.Max(alpha, _weather.GetWeatherPercent((effect.Owner, effect.Comp2)));
        }

        return Math.Clamp(alpha, 0f, 1f);
    }

    /// <summary>
    ///     Clear and fully dark half-sizes in pixels. The clear box keeps CM's 15x15 square reference,
    ///     the fade stretches to the real viewport.
    /// </summary>
    public static (Vector2 ClearHalfSize, Vector2 FullHalfSize) GetOverlayHalfSizes(
        CMUWeatherScreenOverlay overlay,
        float width,
        float height)
    {
        if (overlay == CMUWeatherScreenOverlay.None)
            return default;

        var referenceHalf = MathF.Min(width, height) / 2f;
        var radii = CMUWeatherScreenOverlayData.GetRadii(overlay);
        var tiles = CMUWeatherScreenOverlayData.FullscreenTiles;
        var viewportHalf = new Vector2(width, height) / 2f;

        return (new Vector2(referenceHalf * radii.ClearX / tiles, referenceHalf * radii.ClearY / tiles),
            new Vector2(viewportHalf.X * radii.FullX / tiles, viewportHalf.Y * radii.FullY / tiles));
    }
}
