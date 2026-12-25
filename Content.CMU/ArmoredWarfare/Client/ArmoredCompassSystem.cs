using Robust.Client.Graphics;

namespace Content.Client.CMU14.ArmoredWarfare;

public sealed class ArmoredCompassSystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlays = default!;

    public override void Initialize()
    {
        _overlays.AddOverlay(new ArmoredSightOverlay());
        _overlays.AddOverlay(new ArmoredCompassOverlay());
        _overlays.AddOverlay(new ArmoredSightBlackoutOverlay());
    }

    public override void Shutdown()
    {
        _overlays.RemoveOverlay<ArmoredSightOverlay>();
        _overlays.RemoveOverlay<ArmoredCompassOverlay>();
        _overlays.RemoveOverlay<ArmoredSightBlackoutOverlay>();
    }
}
