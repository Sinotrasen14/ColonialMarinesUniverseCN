using Content.Shared.FixedPoint;

// ReSharper disable CheckNamespace
namespace Content.Shared._RMC14.Xenonids.Plasma;

public sealed partial class XenoPlasmaSystem
{
    /// <summary>Changes a xeno's plasma cap, for mutations. Plasma above the new cap is lost.</summary>
    public void CMUSetMaxPlasma(Entity<XenoPlasmaComponent> xeno, int max)
    {
        xeno.Comp.MaxPlasma = max;
        xeno.Comp.Plasma = FixedPoint2.Min(xeno.Comp.Plasma, max);
        Dirty(xeno);
        UpdateAlert(xeno);
    }
}
