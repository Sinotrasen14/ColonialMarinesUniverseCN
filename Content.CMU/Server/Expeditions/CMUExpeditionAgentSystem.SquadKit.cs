using System.Linq;
using Content.Server.CMU14.Weapons.Ranged.Backblast;
using Content.Shared.CMU14.Backpack;
using Content.Shared.CMU14.Lobby;
using Content.Shared.Storage;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Prototypes;

namespace Content.Server.CMU14.Expeditions;

public sealed partial class CMUExpeditionAgentSystem
{
    private bool ValidSquadKit(string kit)
    {
        if (!CMUOperationKit.Valid(kit, ProtoMan, Factory))
            return false;
        var primary = false;
        foreach (var edit in kit.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            if (edit == "pack=-")
                return false;
            if (!edit.StartsWith("hand=", StringComparison.Ordinal))
                continue;
            if (primary || !ProtoMan.TryIndex<EntityPrototype>(edit[5..], out var weapon) ||
                !weapon.TryComp(out GunComponent? _, Factory))
                return false;
            primary = true;
        }
        return true;
    }

    // Only called on newly spawned agents. The caller discards the staged squad if a kit cannot fit.
    private bool EquipSquadKit(EntityUid uid, CMUExpeditionAgentComponent agent, string kit)
    {
        var gear = CMUOperationKit.Apply(null, kit);
        var displaced = new List<EntityUid>();
        var worn = new Dictionary<string, EntityUid>();
        var slots = _inventory.GetSlotEnumerator(uid);
        while (slots.MoveNext(out var slot))
            if (slot.ContainedEntity is { } item)
                worn[slot.ID] = item;

        // Fit the uniform first. Changing it can temporarily eject the belt and pockets.
        var changes = kit.Split(',').Select(edit => edit.Split('=')[0])
            .Where(slot => slot is not (CMUOperationKit.Hand or CMUOperationKit.Pack))
            .OrderBy(slot => slot switch { "jumpsuit" => 0, "outerClothing" => 1, _ => 2 }).ToArray();
        var success = true;
        foreach (var slot in changes)
        {
            if (_inventory.TryGetSlotEntity(uid, slot, out _) && !_inventory.TryUnequip(uid, slot, silent: true))
            {
                success = false;
                break;
            }
            if (!gear.Equipment.TryGetValue(slot, out var proto))
                continue;
            var item = SpawnAtPosition(proto, Transform(uid).Coordinates);
            if (!_inventory.TryEquip(uid, item, slot, silent: true))
            {
                Del(item);
                success = false;
                break;
            }
            ConfigureLauncher(agent, item);
        }
        foreach (var (slot, original) in worn)
        {
            if (_inventory.TryGetSlotEntity(uid, slot, out var current) && current == original)
                continue;
            if (!changes.Contains(slot) && _inventory.TryEquip(uid, original, slot, silent: true))
                continue;
            if (!changes.Contains(slot))
                success = false;
            // A small pouch is a valid replacement for the issued holster. Do
            // not require it to accept a pistol or a whole AT pack's contents.
            displaced.Add(original);
        }
        var issued = new List<EntityUid>();
        try
        {
            if (!success)
                return false;
            if (gear.Storage.TryGetValue("back", out var supplies))
            {
                if (!_inventory.TryGetSlotEntity(uid, "back", out var pack) || !TryComp<StorageComponent>(pack, out var storage))
                    return false;
                // A pack-only edit can also target a full issued bag. Stage its
                // original contents until all explicit requests have fitted.
                foreach (var item in storage.Container.ContainedEntities.ToArray())
                {
                    if (!_containers.Remove(item, storage.Container, destination: Transform(uid).Coordinates))
                        return false;
                    issued.Add(item);
                }
                foreach (var proto in supplies)
                {
                    var item = SpawnAtPosition(proto, Transform(uid).Coordinates);
                    ConfigureLauncher(agent, item);
                    if (StoreOwnedItem(uid, item, storage))
                        continue;
                    Del(item);
                    return false;
                }
                foreach (var item in issued)
                    if (!StoreOwnedItem(uid, item, storage) && !StoreSupply(uid, item))
                        Del(item);
                issued.Clear();
            }
            // GM selections get first use of their requested slots. Retain
            // as much issued equipment as fits in legal storage on this body.
            foreach (var (slot, old) in worn)
            {
                if (!displaced.Contains(old) || !TryComp<StorageComponent>(old, out var source))
                    continue;
                _inventory.TryGetSlotEntity(uid, slot, out var replacement);
                foreach (var item in source.Container.ContainedEntities.ToArray())
                {
                    if (TryComp<StorageComponent>(replacement, out var destination) && StoreOwnedItem(uid, item, destination))
                        continue;
                    StoreSupply(uid, item);
                }
            }
            return gear.Inhand.Count == 0 || EquipSquadPrimary(uid, agent, gear.Inhand[0]);
        }
        finally
        {
            foreach (var item in issued)
                Del(item);
            foreach (var original in displaced)
                Del(original);
        }
    }

    private bool NativeLauncher(EntityUid item) => HasComp<GunComponent>(item) &&
        (HasComp<CMUBackblastComponent>(item) || HasComp<CMUBackpackRocketLauncherComponent>(item));

    // GM-issued and recovered launchers follow the same firing restrictions as
    // the issued disposable tube. Only configure the instance in AI possession.
    private void ConfigureLauncher(CMUExpeditionAgentComponent agent, EntityUid item)
    {
        if (!NativeLauncher(item))
            return;
        agent.AntiVehicle = true;
        var role = EnsureComp<CMUExpeditionWeaponRoleComponent>(item);
        if (role.Rocket)
            return;
        role.Rocket = true;
        role.Priority = 45;
        role.MinimumRange = 4.5f;
        role.MaximumRange = 6;
        role.BurstLimit = 1;
    }

    private bool EquipSquadPrimary(EntityUid uid, CMUExpeditionAgentComponent agent, EntProtoId primary)
    {
        foreach (var faction in FactionLoadouts.Values)
        {
            var match = faction.Rifles.Concat(faction.Assault).Concat(faction.Support)
                .Concat(faction.Marksmen).Append(faction.Compact).FirstOrDefault(entry => entry.Weapon == primary);
            if (match != null)
                return EquipArmament(uid, agent, match);
        }

        // Other guns keep their native load. The GM can pack additional magazines.
        if (!_guns.TryGetGun(uid, out var old) || !_hands.IsHolding(uid, old.Owner, out var hand))
            return false;
        _wield.TryUnwield(old.Owner, uid);
        if (!_hands.TryDrop(uid, old.Owner))
            return false;
        Del(old.Owner);
        var weapon = SpawnAtPosition(primary, Transform(uid).Coordinates);
        ConfigureLauncher(agent, weapon);
        if (!_hands.TryPickup(uid, weapon, hand, animate: false))
        {
            Del(weapon);
            return false;
        }
        agent.Rifle = weapon;
        agent.NextWeaponChoice = _timing.CurTime;
        ActivateWeapon(uid, weapon);
        return true;
    }
}
