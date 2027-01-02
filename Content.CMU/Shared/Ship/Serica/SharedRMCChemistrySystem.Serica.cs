using Content.Shared.CMU14.Ship.Serica;
using Content.Shared.FixedPoint;

namespace Content.Shared._RMC14.Chemistry;

public abstract partial class SharedRMCChemistrySystem
{
    // CM14's network meters chemical supply in shared energy units. Return the amount
    // accepted so an offline or full laboratory never consumes the sample.
    public FixedPoint2 ReceiveSericaSample(FixedPoint2 available)
    {
        var stores = EntityQueryEnumerator<RMCChemicalStorageComponent, TransformComponent>();
        while (stores.MoveNext(out var uid, out var storage, out var transform))
        {
            if (storage.Network != "RMCChemStorageResearch" || !HasComp<CMUSericaDeckComponent>(transform.GridUid))
                continue;
            var amount = FixedPoint2.Min(available, storage.MaxEnergy - storage.Energy);
            if (amount <= 0)
                continue;
            ChangeStorageEnergy((uid, storage), storage.Energy + amount);
            return amount;
        }
        return FixedPoint2.Zero;
    }
}
