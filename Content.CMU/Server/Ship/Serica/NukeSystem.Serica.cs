using Content.Shared.Nuke;

namespace Content.Server.Nuke;

public sealed partial class NukeSystem
{
    public float? GetArmedSeconds(NukeComponent nuke)
        => nuke.Status == NukeStatus.ARMED ? nuke.RemainingTime : null;
}
