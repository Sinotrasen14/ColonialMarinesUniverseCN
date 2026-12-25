using System.Numerics;
using Content.Shared.CMU14.ArmoredWarfare;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;

namespace Content.Client.CMU14.ArmoredWarfare;

/// <summary>
///     What a tank crew post can see outside: its sector, with everything else darkened, and a clear range around
///     the tank beyond which the view blurs. The driver sees 90° straight off the hull, the gunner 30° narrowing to
///     10° as they aim, and the commander's vision block 60° wherever they turn it, without blur. Distances are counted in screen distances: the reach of a
///     normal view from its centre to its edge. HUD overlays draw after this and stay sharp.
/// </summary>
public sealed class ArmoredSightOverlay : Overlay
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    private static readonly ProtoId<ShaderPrototype> Shader = "CMUArmoredSight";

    private const float DriverSector = 90f;
    private const float GunnerSector = 30f;
    private const float AimedSector = 10f;
    private const float CommanderSector = 60f;
    /// <summary>Clear range, then the range by which the blur is full, in screen distances.</summary>
    private const float ClearDistances = 2f;
    private const float BlurDistances = 3f;
    /// <summary>The aimed gunner's clear hole around the crosshair, in screen distances.</summary>
    private const float HoleDistances = 0.6f;
    /// <summary>The tank itself, in tiles from its centre, is never darkened.</summary>
    private const float CoreTiles = 2.2f;
    private const float Darkness = 1f;

    private readonly ShaderInstance _shader;
    private readonly SharedTransformSystem _transform;
    private readonly ArmoredLookSystem _look;
    private readonly ArmoredGunnerSystem _gunners;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;
    public override bool RequestScreenTexture => true;

    public ArmoredSightOverlay()
    {
        IoCManager.InjectDependencies(this);
        _shader = _prototypes.Index(Shader).InstanceUnique();
        _transform = _entities.System<SharedTransformSystem>();
        _look = _entities.System<ArmoredLookSystem>();
        _gunners = _entities.System<ArmoredGunnerSystem>();
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return args.Viewport.Eye != null && _player.LocalEntity is { } local &&
               _entities.HasComponent<CMUArmoredCrewViewComponent>(local);
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (args.Viewport.Eye is not { } eye || _player.LocalEntity is not { } local)
            return;

        if (!_look.TryGetLook(local, out var post, out var vehicle, out var look) || ScreenTexture == null)
        {
            Blackout(args);
            return;
        }

        var viewport = args.Viewport;
        var tank = _transform.GetMapCoordinates(vehicle);
        if (tank.MapId != args.MapId)
            return;

        // Viewport pixels with the origin at the bottom left, as the shader's FRAGCOORD counts them.
        Vector2 Pixel(Vector2 world)
        {
            var local = viewport.WorldToLocal(world);
            return new Vector2(local.X, viewport.Size.Y - local.Y);
        }

        var origin = Pixel(tank.Position);
        var toward = Pixel(tank.Position + Vector2.Normalize(look)) - origin;
        if (toward.LengthSquared() < 0.0001f)
        {
            Blackout(args);
            return;
        }

        var zoom = MathF.Max(eye.Zoom.X, 0.01f);
        var screenDistance = MathF.Min(viewport.Size.X, viewport.Size.Y) / 2f / zoom;
        var tile = (Pixel(tank.Position + new Vector2(1, 0)) - origin).Length();

        var sector = CommanderSector;
        var clear = float.MaxValue;
        var hole = Vector2.Zero;
        var holeRadius = 0f;
        switch (post)
        {
            case ArmoredPost.Driver:
                sector = DriverSector;
                clear = ClearDistances * screenDistance;
                break;
            case ArmoredPost.Gunner:
                var aim = _entities.TryGetComponent(local, out CMUArmoredGunnerComponent? gunner)
                    ? _gunners.AimFraction(gunner)
                    : 0f;
                sector = MathHelper.Lerp(GunnerSector, AimedSector, aim);
                clear = ClearDistances * screenDistance;
                var mouse = _eye.ScreenToMap(_input.MouseScreenPosition);
                if (aim > 0f && mouse.MapId == tank.MapId)
                {
                    hole = Pixel(mouse.Position);
                    holeRadius = HoleDistances * screenDistance * aim;
                }

                break;
        }

        var blurFull = clear == float.MaxValue ? float.MaxValue : BlurDistances * screenDistance;
        _shader.SetParameter("SCREEN_TEXTURE", ScreenTexture);
        _shader.SetParameter("origin", origin);
        _shader.SetParameter("lookDir", Vector2.Normalize(toward));
        _shader.SetParameter("halfAngle", MathHelper.DegreesToRadians(sector / 2f));
        _shader.SetParameter("coreRadius", CoreTiles * tile);
        _shader.SetParameter("clearRadius", MathF.Min(clear, 1e7f));
        _shader.SetParameter("blurRadius", MathF.Min(blurFull, 2e7f));
        _shader.SetParameter("blurPixels", MathF.Max(3f, viewport.Size.Y / 240f));
        _shader.SetParameter("hole", hole);
        _shader.SetParameter("holeRadius", holeRadius);
        _shader.SetParameter("darkness", Darkness);

        var handle = args.WorldHandle;
        handle.UseShader(_shader);
        handle.DrawRect(args.WorldBounds, Color.White);
        handle.UseShader(null);
    }

    private static void Blackout(in OverlayDrawArgs args)
    {
        var handle = args.WorldHandle;
        handle.UseShader(null);
        handle.DrawRect(args.WorldBounds, Color.Black);
    }
}

/// <summary>Conceals the final composed game viewport when a crew sight cannot resolve its direction.</summary>
public sealed class ArmoredSightBlackoutOverlay : Overlay
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IPlayerManager _player = default!;
    private readonly ArmoredLookSystem _look;

    public override OverlaySpace Space => OverlaySpace.ScreenSpace;

    public ArmoredSightBlackoutOverlay()
    {
        IoCManager.InjectDependencies(this);
        _look = _entities.System<ArmoredLookSystem>();
        ZIndex = 1000;
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return args.ViewportControl != null && ReferenceEquals(args.ViewportControl, _eye.MainViewport) &&
               _player.LocalEntity is { } local &&
               _entities.HasComponent<CMUArmoredCrewViewComponent>(local) &&
               !_look.TryGetLook(local, out _, out _, out _);
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        args.ScreenHandle.DrawRect(args.ViewportBounds, Color.Black);
    }
}
