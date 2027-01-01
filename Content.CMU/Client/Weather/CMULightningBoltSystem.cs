using System.Numerics;
using Content.Client.CMU14.Particles;
using Content.Shared.CMU14.Particles;
using Content.Shared.CMU14.Weather;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Client.CMU14.Weather;

/// <summary>
///     Draws lightning strikes as a glowing, forked bolt from the top of the screen that fades at once, and leaves
///     embers hanging where it was. The shape is different every time.
/// </summary>
public sealed partial class CMULightningBoltSystem : EntitySystem
{
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ParticleSystem _particles = default!;

    private static readonly ProtoId<ParticleEffectPrototype> Embers = "CMULightningEmbers";

    /// <summary>Tall enough to always leave the top of the screen.</summary>
    private const float Height = 22;
    private const float Step = 0.2f;

    /// <summary>Half the width of each layer, from the outer glow to the core.</summary>
    private static readonly float[] LayerWidths = { 0.55f, 0.38f, 0.24f, 0.13f, 0.06f };

    /// <summary>How thick a branch is next to the bolt.</summary>
    private const float BranchWidth = 0.4f;
    private const float BranchChance = 0.09f;

    /// <summary>Tiles between puffs of embers along the bolt.</summary>
    private const float EmberSpacing = 0.6f;

    public static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(0.35);

    public readonly List<Bolt> Bolts = new();

    public override void Initialize()
    {
        SubscribeNetworkEvent<CMULightningBoltEvent>(OnBolt);
        _overlays.AddOverlay(new CMULightningBoltOverlay(this, _timing));
    }

    public override void Shutdown()
    {
        _overlays.RemoveOverlay<CMULightningBoltOverlay>();
    }

    public override void FrameUpdate(float frameTime)
    {
        Bolts.RemoveAll(bolt => _timing.RealTime - bolt.Start > Lifetime);
    }

    private void OnBolt(CMULightningBoltEvent ev)
    {
        var points = new Vector2[(int) (Height / Step) + 1];
        for (var i = 0; i < points.Length; i++)
        {
            points[i] = new Vector2(0, i * Step);
        }

        // Wide bends, with smaller and smaller kinks on top.
        AddWaver(points, 5f, 1.6f);
        AddWaver(points, 1.8f, 0.5f);
        AddWaver(points, 0.6f, 0.16f);

        var branches = new List<Vector2[][]>();
        for (var i = 5; i < points.Length; i++)
        {
            if (_random.Prob(BranchChance))
                branches.Add(GetLayers(GetBranch(points[i]), BranchWidth, false));
        }

        // The bolt is drawn upright on the screen, so its embers have to be turned the same way.
        var rotation = -_eye.CurrentEye.Rotation;
        for (var i = 0; i < points.Length; i += (int) MathF.Round(EmberSpacing / Step))
        {
            _particles.CreateParticle(Embers, ev.Coords.Offset(rotation.RotateVec(points[i])));
        }

        Bolts.Add(new Bolt(ev.Coords, _timing.RealTime, GetLayers(points, 1, true), branches));
    }

    /// <summary>A short, jagged line that forks off downwards.</summary>
    private Vector2[] GetBranch(Vector2 point)
    {
        var side = _random.Prob(0.5f) ? 1 : -1;
        var branch = new Vector2[_random.Next(4, 9)];
        branch[0] = point;
        for (var i = 1; i < branch.Length; i++)
        {
            point += new Vector2(side * _random.NextFloat(0.08f, 0.4f), -_random.NextFloat(0.1f, 0.4f));
            branch[i] = Vector2.Max(point, new Vector2(point.X, 0));
        }

        return branch;
    }

    private static Vector2[][] GetLayers(Vector2[] points, float width, bool sideways)
    {
        var layers = new Vector2[LayerWidths.Length][];
        for (var i = 0; i < layers.Length; i++)
        {
            layers[i] = GetStrip(points, LayerWidths[i] * width, sideways);
        }

        return layers;
    }

    /// <summary>
    ///     Pushes the points sideways by smooth noise that is zero at the ground, so the bolt still lands on its spot.
    /// </summary>
    private void AddWaver(Vector2[] points, float wavelength, float strength)
    {
        var from = 0f;
        var to = _random.NextFloat(-strength, strength);
        var bend = 0;
        for (var i = 0; i < points.Length; i++)
        {
            var position = points[i].Y / wavelength;
            while (position >= bend + 1)
            {
                bend++;
                from = to;
                to = _random.NextFloat(-strength, strength);
            }

            var t = position - bend;
            points[i].X += from + (to - from) * t * t * (3 - 2 * t);
        }
    }

    /// <summary>
    ///     Widens the line into a triangle strip. The upright bolt is widened straight sideways, so its wide layers
    ///     never fold over themselves on a tight bend. Branches can lie almost flat, so they are widened across.
    /// </summary>
    private static Vector2[] GetStrip(Vector2[] points, float halfWidth, bool sideways)
    {
        var strip = new Vector2[points.Length * 2];
        for (var i = 0; i < points.Length; i++)
        {
            var side = new Vector2(halfWidth, 0);
            if (!sideways)
            {
                var direction = points[Math.Min(i + 1, points.Length - 1)] - points[Math.Max(i - 1, 0)];
                side = Vector2.Normalize(new Vector2(-direction.Y, direction.X)) * halfWidth;
            }

            strip[i * 2] = points[i] - side;
            strip[i * 2 + 1] = points[i] + side;
        }

        return strip;
    }

    public sealed record Bolt(
        MapCoordinates Coords,
        TimeSpan Start,
        Vector2[][] Layers,
        List<Vector2[][]> Branches);
}

public sealed class CMULightningBoltOverlay(CMULightningBoltSystem system, IGameTiming timing) : Overlay
{
    private static readonly Color GlowColor = Color.FromHex("#A9C8FF");

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return system.Bolts.Count > 0;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var handle = args.WorldHandle;
        var rotation = args.Viewport.Eye?.Rotation ?? Angle.Zero;
        foreach (var bolt in system.Bolts)
        {
            if (bolt.Coords.MapId != args.MapId)
                continue;

            // Turned against the eye, so the bolt always comes from the top of the screen.
            handle.SetTransform(Matrix3Helpers.CreateTransform(bolt.Coords.Position, -rotation));

            var elapsed = timing.RealTime - bolt.Start;
            var alpha = 1 - (float) (elapsed / CMULightningBoltSystem.Lifetime);
            if (alpha > 0)
            {
                DrawLayers(handle, bolt.Layers, alpha);
                foreach (var branch in bolt.Branches)
                {
                    DrawLayers(handle, branch, alpha * 0.8f);
                }
            }
        }

        handle.SetTransform(Matrix3x2.Identity);
    }

    private static void DrawLayers(DrawingHandleWorld handle, Vector2[][] layers, float alpha)
    {
        for (var i = 0; i < layers.Length; i++)
        {
            // The faint layers add up to a soft glow around the white core.
            var core = i == layers.Length - 1;
            var color = core ? Color.White.WithAlpha(alpha) : GlowColor.WithAlpha(alpha * (0.08f + 0.09f * i));
            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleStrip, layers[i], color);
        }
    }
}
