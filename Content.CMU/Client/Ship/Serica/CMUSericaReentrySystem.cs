using Content.Client.Parallax;
using Content.Client.Viewport;
using Content.Shared.CMU14.Ship.Serica;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client.CMU14.Ship.Serica;

public sealed partial class CMUSericaReentrySystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IGameTiming _time = default!;

    public override void Initialize()
    {
        base.Initialize();
        _overlays.AddOverlay(new ReentryOverlay(EntityManager, _prototypes, _time));
    }

    public override void Shutdown()
    {
        _overlays.RemoveOverlay<ReentryOverlay>();
        base.Shutdown();
    }

    // Share the parallax pass. The hull, other decks, characters and window frames
    // are drawn afterwards, so this can only color exposed sky.
    private sealed class ReentryOverlay : Overlay
    {
        private readonly IEntityManager _entities;
        private readonly IPrototypeManager _prototypes;
        private readonly IGameTiming _time;
        private ShaderInstance? _shader;

        public ReentryOverlay(IEntityManager entities, IPrototypeManager prototypes, IGameTiming time)
        {
            _entities = entities;
            _prototypes = prototypes;
            _time = time;
            ZIndex = ParallaxSystem.ParallaxZIndex + 1;
        }

        public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowWorld;

        protected override void Draw(in OverlayDrawArgs args)
        {
            if (args.Viewport.Eye is ScalingViewport.ZEye eye && eye.LowestDepth != eye.Depth)
                return;

            var query = _entities.EntityQueryEnumerator<CMUSericaDeckComponent, TransformComponent>();
            while (query.MoveNext(out var deck, out var transform))
            {
                if (transform.MapID != args.MapId || deck.Phase != CMUSericaPhase.Descending)
                    continue;

                var elapsed = (float)(_time.CurTime - deck.ApproachStarted).TotalSeconds;
                if (elapsed <= 33 || elapsed > CMUSericaState.ApproachSeconds + 1)
                    return;

                var box = args.WorldAABB;
                _shader ??= _prototypes.Index<ShaderPrototype>("CMUSericaReentry").InstanceUnique();
                _shader.SetParameter("elapsed", elapsed);
                _shader.SetParameter("origin", box.BottomLeft);
                _shader.SetParameter("span", box.Size);
                args.WorldHandle.UseShader(_shader);
                args.WorldHandle.DrawTextureRect(Texture.White, box);
                args.WorldHandle.UseShader(null);
                return;
            }
        }

        protected override void DisposeBehavior()
        {
            _shader?.Dispose();
            base.DisposeBehavior();
        }
    }
}
