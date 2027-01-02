using Content.Shared._RMC14.Stamina;
using Content.Shared.Popups;
using Robust.Shared.Prototypes;

namespace Content.Shared.CMU14.Weapons.Taser;

// Taser current without a taser, for things like lightning.
public sealed partial class CMUTetherTaserSystem
{
    /// <summary>
    /// Shocks someone as hard as a taser held on them until its convulsions peak, without its sparks and
    /// clicks. Like a taser, it does nothing to anyone without stamina. The dead only twitch.
    /// </summary>
    public void Shock(EntityUid target, EntProtoId<CMUTetherTaserComponent> taser, TimeSpan duration)
    {
        if (_net.IsClient ||
            !HasComp<RMCStaminaComponent>(target) ||
            !taser.TryGet(out var settings, _prototypes, Factory))
        {
            return;
        }

        var now = _timing.CurTime;
        var shocked = EnsureComp<CMUTaserShockedComponent>(target);
        shocked.Taser = taser;
        shocked.EndsAt = now + duration;
        shocked.NextPulse = now;

        PopupStage(target, "cmu-taser-stage-convulsing", PopupType.MediumCaution);
        if (_mobState.IsDead(target))
            return;

        var scream = new CMUTaserEmoteEvent(settings.ScreamEmote);
        RaiseLocalEvent(target, ref scream);
    }

    private void UpdateShocked()
    {
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<CMUTaserShockedComponent>();
        while (query.MoveNext(out var uid, out var shocked))
        {
            if (now >= shocked.EndsAt || !shocked.Taser.TryGet(out var taser, _prototypes, Factory))
            {
                RemCompDeferred<CMUTaserShockedComponent>(uid);
                continue;
            }

            if (now < shocked.NextPulse)
                continue;

            shocked.NextPulse = now + taser.PulseInterval;
            RunCurrent(taser, uid, taser.ConvulsePeakAfter, 0);
        }
    }
}
