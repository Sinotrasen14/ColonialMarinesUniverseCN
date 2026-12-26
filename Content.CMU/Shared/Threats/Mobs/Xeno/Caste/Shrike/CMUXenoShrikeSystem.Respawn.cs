using Content.Shared.Mobs;
using Robust.Shared.Timing;

namespace Content.Shared.CMU14.Threats.Mobs.Xeno.Caste.Shrike;

public sealed partial class CMUXenoShrikeSystem
{
    [Dependency] private IGameTiming _timing = default!;

    private void OnShrikeMobStateChanged(Entity<CMUXenoShrikeComponent> ent, ref MobStateChangedEvent args)
    {
        if (_net.IsClient || args.NewMobState != MobState.Dead || _hive.GetHive(ent.Owner) is not { } hive)
            return;

        EnsureComp<CMUShrikeHiveComponent>(hive).NextShrikeAt = _timing.CurTime + ent.Comp.RespawnCooldown;
    }

    /// <summary>How long the hive still has to wait for a new Shrike, or zero.</summary>
    public TimeSpan GetRespawnCooldown(EntityUid? hive)
    {
        if (!TryComp(hive, out CMUShrikeHiveComponent? comp) || comp.NextShrikeAt <= _timing.CurTime)
            return TimeSpan.Zero;

        return comp.NextShrikeAt - _timing.CurTime;
    }
}
