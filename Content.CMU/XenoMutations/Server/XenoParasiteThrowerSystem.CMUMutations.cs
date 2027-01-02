using System.Numerics;
using Content.Shared._RMC14.Xenonids.Parasite;
using Content.Shared._RMC14.Xenonids.Projectile.Parasite;

// ReSharper disable CheckNamespace
namespace Content.Server._RMC14.Xenonids.Parasite;

public sealed partial class XenoParasiteThrowerSystem
{
    /// <summary>Drops a stored parasite next to the xeno, ready to hunt once it has recovered from a thrown one's stun.</summary>
    public void CMUDropParasite(Entity<XenoParasiteThrowerComponent> xeno)
    {
        if (xeno.Comp.CurParasites <= 0 || RemoveParasite(xeno) is not { } parasite)
            return;

        _hive.SetSameHive(xeno.Owner, parasite);
        _rmcObstacleSlamming.MakeImmune(parasite);
        _transform.DropNextTo(parasite, xeno.Owner);
        _stun.TryStun(parasite, xeno.Comp.ThrownParasiteStunDuration, true);
        _throw.TryThrow(parasite, _random.NextAngle().RotateVec(Vector2.One) * 0.3f, 3);
        if (TryComp(parasite, out ParasiteAIComponent? ai))
            _parasite.GoActive((parasite, ai));
    }
}
