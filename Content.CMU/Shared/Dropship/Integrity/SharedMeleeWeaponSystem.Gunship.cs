using Content.Shared._RMC14.Xenonids;
using Content.Shared.CMU14.Dropship.Integrity;
using Content.Shared.Damage;

namespace Content.Shared.Weapons.Melee;

public abstract partial class SharedMeleeWeaponSystem
{
    // Intact hull walls have no local damage pool. Doors and wreck pieces use normal damage instead.
    private EntityUid? GetClawHull(EntityUid user, EntityUid weapon, EntityUid wall)
    {
        if (user != weapon
            || !HasComp<DropshipHullComponent>(wall)
            || _damageQuery.HasComponent(wall)
            || !HasComp<XenoComponent>(user)
            || Transform(wall) is not { Anchored: true, GridUid: { } grid }
            || !TryComp(grid, out DropshipIntegrityComponent? hull)
            || hull.Crashing
            || hull.Wrecked)
            return null;

        return grid;
    }

    private void AddClawHullTarget(EntityUid user, EntityUid weapon, List<EntityUid> entities, List<EntityUid> targets)
    {
        // A wide swing may catch a hatch or several wall fixtures on the same ship.
        if (targets.Count != 0)
            return;

        foreach (var entity in entities)
        {
            if (GetClawHull(user, weapon, entity) == null)
                continue;

            targets.Add(entity);
            return;
        }
    }

    private DamageSpecifier? TryClawHull(EntityUid user, EntityUid weapon, EntityUid wall, DamageSpecifier damage)
    {
        if (GetClawHull(user, weapon, wall) is not { } grid)
            return null;

        var ev = new CMUXenoHullDamageEvent(damage.GetTotal().Float());
        RaiseLocalEvent(grid, ref ev);
        return damage;
    }
}
