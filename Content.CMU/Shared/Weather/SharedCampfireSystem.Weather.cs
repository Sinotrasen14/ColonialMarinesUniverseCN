namespace Content.Shared._RMC14.Campfire;

// CMU14: CMU weather smothers campfires through the campfire's own fuel timer.
public abstract partial class SharedCampfireSystem
{
    /// <summary>
    ///     Burns <paramref name="reduction"/> of a lit campfire's fuel, as if it had burned that much longer.
    ///     The normal fuel tick then consumes the fuel and puts the fire out, with its usual popup and visuals.
    /// </summary>
    public void WeatherSmother(EntityUid uid, TimeSpan reduction)
    {
        if (reduction <= TimeSpan.Zero ||
            !TryComp(uid, out CampfireComponent? campfire) ||
            !campfire.Lit ||
            !campfire.FuelRequired)
        {
            return;
        }

        // The fuel tick consumes one unit per pass, so never push past one unit's burn time.
        var litAt = campfire.LitAt ?? _timing.CurTime;
        var earliest = _timing.CurTime - campfire.BurnDuration;
        campfire.LitAt = litAt - reduction < earliest ? earliest : litAt - reduction;
        Dirty(uid, campfire);
    }
}
