namespace Content.Shared._RMC14.Atmos;

// CMU14: CMU weather smothers tile fires. Lives here so the weather needs no access to tile fires.
public abstract partial class SharedRMCFlammableSystem
{
    /// <summary>
    ///     Burns a tile fire's remaining time down by <paramref name="reduction"/>, putting it out when nothing is left.
    /// </summary>
    public void WeatherSmotherTileFire(EntityUid uid, TimeSpan reduction)
    {
        if (reduction <= TimeSpan.Zero || !TryComp(uid, out TileFireComponent? fire))
            return;

        var remaining = fire.SpawnedAt + fire.Duration - _timing.CurTime;
        if (remaining <= reduction)
        {
            QueueDel(uid);
            return;
        }

        fire.Duration -= reduction;
        Dirty(uid, fire);
    }
}
