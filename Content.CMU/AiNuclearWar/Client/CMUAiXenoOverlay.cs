using System.Numerics;
using Content.Shared.CMU14.AiNuclearWar;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Enums;

namespace Content.Client.CMU14.AiNuclearWar;

public sealed partial class CMUAiXenoOverlaySystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IResourceCache _resources = default!;

    private CMUAiXenoOverlay? _overlay;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<CMUAiXenoOverlayEvent>(OnOverlay);
    }

    public override void Shutdown()
    {
        Remove();
        base.Shutdown();
    }

    private void OnOverlay(CMUAiXenoOverlayEvent ev)
    {
        if (!ev.Shown)
        {
            Remove();
            return;
        }

        if (_overlay == null)
        {
            _overlay = new CMUAiXenoOverlay(EntityManager, _resources);
            _overlays.AddOverlay(_overlay);
        }

        _overlay.Xenos = ev.Xenos;
        _overlay.Squads = ev.Squads;
        _overlay.Deaths = ev.Deaths;
    }

    private void Remove()
    {
        if (_overlay == null)
            return;

        _overlays.RemoveOverlay(_overlay);
        _overlay = null;
    }
}

/// <summary>
///     Writes what each AI xeno does below it, with a line to where it is headed. Squads have a flag where they gather
///     and a line to their target. Skulls are where xenos lately died, which others go around.
/// </summary>
public sealed class CMUAiXenoOverlay(IEntityManager entities, IResourceCache resources) : Overlay
{
    private static readonly Color LineColor = Color.Yellow.WithAlpha(0.35f);

    private const string Marks = "/Textures/CMU14/Interface/ai_hive_marks.rsi";

    /// <summary>Tiles the skull is wide and high.</summary>
    private const float SkullSize = 1;

    /// <summary>Tiles the flag is wide and high.</summary>
    private const float FlagSize = 1.5f;

    /// <summary>Where the foot of the pole is in the sprite, as a share of its size.</summary>
    private static readonly Vector2 FlagFoot = new(4.5f / 16, 15f / 16);

    private readonly SharedTransformSystem _transform = entities.System<SharedTransformSystem>();
    private readonly Font _font = new VectorFont(resources.GetResource<FontResource>("/Fonts/NotoSans/NotoSans-Regular.ttf"), 10);

    // Both are grey, to be colored.
    private readonly Texture _flag = resources.GetResource<RSIResource>(Marks).RSI["flag"].Frame0;
    private readonly Texture _skull = resources.GetResource<RSIResource>(Marks).RSI["death"].Frame0;

    public List<CMUAiXenoStatus> Xenos = new();
    public List<CMUAiSquadStatus> Squads = new();
    public List<CMUAiDeathStatus> Deaths = new();

    public override OverlaySpace Space => OverlaySpace.ScreenSpace;

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (args.ViewportControl == null)
            return;

        // Below everything else.
        foreach (var death in Deaths)
        {
            if (death.Map != args.MapId || !args.WorldAABB.Enlarged(2).Contains(death.Position))
                continue;

            var center = args.ViewportControl.WorldToScreen(death.Position);
            var tile = (args.ViewportControl.WorldToScreen(death.Position + Vector2.UnitX) - center).Length();
            var size = new Vector2(tile * SkullSize);
            var color = Color.InterpolateBetween(Color.Yellow, Color.Red, death.Share);
            args.ScreenHandle.DrawTextureRect(_skull, UIBox2.FromDimensions(center - size / 2, size), color);
            Write(args.ScreenHandle, center + new Vector2(0, size.Y / 2 - 10), death.Text, color);
        }

        foreach (var status in Xenos)
        {
            // Those out of view are not known here.
            if (!entities.TryGetEntity(status.Xeno, out var uid) ||
                !entities.TryGetComponent(uid, out TransformComponent? xform) || xform.MapID != args.MapId)
                continue;

            var position = _transform.GetWorldPosition(xform);
            if (!args.WorldAABB.Contains(position))
                continue;

            var screen = args.ViewportControl.WorldToScreen(position);
            if (status.HasGoal)
                args.ScreenHandle.DrawLine(screen, args.ViewportControl.WorldToScreen(status.Goal), LineColor);

            Write(args.ScreenHandle, screen, status.Text, Color.White);
        }

        foreach (var squad in Squads)
        {
            if (squad.Map != args.MapId)
                continue;

            var color = CMUAiSquadColors.Get(squad.Number);
            var foot = args.ViewportControl.WorldToScreen(squad.Position);
            args.ScreenHandle.DrawLine(foot, args.ViewportControl.WorldToScreen(squad.Target), color.WithAlpha(0.6f));
            if (!args.WorldAABB.Enlarged(2).Contains(squad.Position))
                continue;

            var tile = (args.ViewportControl.WorldToScreen(squad.Position + Vector2.UnitX) - foot).Length();
            var size = new Vector2(tile * FlagSize);
            args.ScreenHandle.DrawTextureRect(_flag, UIBox2.FromDimensions(foot - size * FlagFoot, size), color);
            Write(args.ScreenHandle, foot, squad.Text, color);
        }
    }

    private void Write(DrawingHandleScreen handle, Vector2 above, string text, Color color)
    {
        var size = handle.GetDimensions(_font, text, 1f);
        var topLeft = above + new Vector2(-size.X / 2, 14);
        handle.DrawRect(UIBox2.FromDimensions(topLeft - new Vector2(2), size + new Vector2(4)), Color.Black.WithAlpha(0.5f));
        handle.DrawString(_font, topLeft, text, color);
    }
}
