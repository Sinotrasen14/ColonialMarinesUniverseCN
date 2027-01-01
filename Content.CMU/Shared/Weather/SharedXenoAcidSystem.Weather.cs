namespace Content.Shared._RMC14.Xenonids.Acid;

// CMU14: CMU weather dilutes acid. Lives here so the weather needs no access to acid components.
public abstract partial class SharedXenoAcidSystem
{
    /// <summary>
    ///     Scales the acid on <paramref name="uid"/>: its remaining time and damage are multiplied by
    ///     <paramref name="multiplier"/>, and it washes off entirely at zero.
    /// </summary>
    public void DiluteAcid(EntityUid uid, float multiplier)
    {
        if (multiplier >= 1)
            return;

        if (multiplier <= 0)
        {
            RemoveAcid(uid);
            return;
        }

        var now = _timing.CurTime;
        if (TryComp(uid, out TimedCorrodingComponent? timed))
        {
            timed.CorrodesAt = now + (timed.CorrodesAt - now) * multiplier;
            timed.Dps *= multiplier;
            timed.LightDps *= multiplier;
            Dirty(uid, timed);
        }

        if (TryComp(uid, out DamageableCorrodingComponent? damageable))
        {
            damageable.AcidExpiresAt = now + (damageable.AcidExpiresAt - now) * multiplier;
            damageable.Dps *= multiplier;
            damageable.Damage *= multiplier;
            Dirty(uid, damageable);
        }
    }
}
