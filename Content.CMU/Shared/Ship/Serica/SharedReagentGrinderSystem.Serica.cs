using Content.Shared.Kitchen.Components;

namespace Content.Shared.Kitchen.EntitySystems;

public abstract partial class SharedReagentGrinderSystem
{
    public bool TryInstallSericaUpgrade(Entity<ReagentGrinderComponent> ent)
    {
        if (ent.Comp.StorageMaxEntities != 16 || IsActive(ent.AsNullable()))
            return false;

        ent.Comp.StorageMaxEntities = 25;
        ent.Comp.WorkTimeMultiplier = 0.5f;
        Dirty(ent);
        UpdateUi(ent.Owner);
        return true;
    }
}
