using Robust.Shared.Serialization;

namespace Content.Shared.CMU14.Vendors.Loadouts;

/// <summary>
///     A loadout a player saved at an automated loadout vendor. Kept in the database as JSON between
///     rounds, and sent to the client when they look at it.
/// </summary>
[Serializable, NetSerializable]
public sealed class CMUSavedLoadout
{
    public string Category = string.Empty;
    public string Name = string.Empty;
    public int Version = CMULoadoutSlots.CurrentVersion;

    /// <summary>
    ///     Who saved it: their platoon (USCM, HAZOPS, UPP...), or their job's faction outside one. Only a
    ///     label: anyone with the role can print it, with closest matches for gear their vendors don't stock.
    /// </summary>
    public string? Faction;

    /// <summary>A line the player wrote about the kit, shown to whoever looks at it.</summary>
    public string? Note;

    /// <summary>The player keeps it at the top of its role's list.</summary>
    public bool Pinned;

    /// <summary>Inventory slot name to the item worn there.</summary>
    public Dictionary<string, CMULoadoutItem> Slots = new();

    public int CountItems()
    {
        var count = 0;
        foreach (var item in Slots.Values)
        {
            count += item.CountItems();
        }

        return count;
    }

    /// <summary>Takes out an item and everything inside it. False when it isn't in this loadout.</summary>
    public bool Remove(CMULoadoutItem item)
    {
        foreach (var (slot, worn) in Slots)
        {
            if (worn == item)
                return Slots.Remove(slot);
        }

        foreach (var parent in Flatten())
        {
            if (parent.Contents?.Remove(item) != true)
                continue;

            if (parent.Contents.Count == 0)
                parent.Contents = null;

            return true;
        }

        return false;
    }

    /// <summary>
    ///     Every item in a fixed order, each before what is inside it. Client and server number items by it.
    /// </summary>
    public IEnumerable<CMULoadoutItem> Flatten()
    {
        foreach (var slot in CMULoadoutSlots.EquipOrder)
        {
            if (!Slots.TryGetValue(slot, out var worn))
                continue;

            foreach (var item in worn.Flatten())
            {
                yield return item;
            }
        }
    }
}

/// <summary>
///     One item and what was inside it. Only prototypes, counts and
///     storage positions are kept, never live state like ammo left in a magazine.
/// </summary>
[Serializable, NetSerializable, DataDefinition]
public sealed partial class CMULoadoutItem
{
    [DataField(required: true)]
    public string Proto = string.Empty;

    /// <summary>The container of the parent item this sits in. Null for worn items.</summary>
    [DataField]
    public string? Container;

    /// <summary>Stack count, for stackable items.</summary>
    [DataField]
    public int? Count;

    /// <summary>Where it sat in grid storage, so the layout comes back the same.</summary>
    [DataField]
    public int? X;

    [DataField]
    public int? Y;

    [DataField]
    public byte? Dir;

    /// <summary>
    ///     True for a meal, and a pill bottle or packet, flare pouch or flare pack holding just what it comes with. That isn't listed in
    ///     <see cref="Contents"/>, as it would be most of a corpsman's kit.
    /// </summary>
    [DataField]
    public bool? Filled;

    [DataField]
    public List<CMULoadoutItem>? Contents;

    /// <summary>This item and everything inside it.</summary>
    public IEnumerable<CMULoadoutItem> Flatten()
    {
        yield return this;
        if (Contents == null)
            yield break;

        foreach (var child in Contents)
        {
            foreach (var item in child.Flatten())
            {
                yield return item;
            }
        }
    }

    public int CountItems()
    {
        var count = 1;
        if (Contents == null)
            return count;

        foreach (var child in Contents)
        {
            count += child.CountItems();
        }

        return count;
    }
}

/// <summary>
///     Everything a player has saved, stored as one row per player.
/// </summary>
[Serializable, NetSerializable]
public sealed class CMUSavedLoadoutList
{
    public int Version = CMULoadoutSlots.CurrentVersion;
    public List<CMUSavedLoadout> Loadouts = new();

    /// <summary>
    ///     Replacements the player chose for gear their vendors don't stock, newest first, by the item they
    ///     stand in for. Several are kept as each platoon stocks its own. They apply to every loadout.
    /// </summary>
    public Dictionary<string, List<string>>? Replacements;
}

public static class CMULoadoutSlots
{
    public const int CurrentVersion = 1;

    /// <summary>Loadouts one player can keep, over all roles.</summary>
    public const int MaxSavedLoadouts = 100;

    /// <summary>Loadouts one player can have public at once, so the shared list stays readable.</summary>
    public const int MaxPublicLoadouts = 10;

    public const int MaxNameLength = 32;
    public const int MaxNoteLength = 200;
    public const int MaxPlayerNameLength = 64;

    /// <summary>Items a player can have chosen replacements for, and how many are remembered for each.</summary>
    public const int MaxReplacedItems = 200;
    public const int MaxReplacementsPerItem = 10;

    /// <summary>How deep containers inside containers are saved.</summary>
    public const int MaxDepth = 6;

    /// <summary>Items per loadout, so a single save can't grow the database row without bound.</summary>
    public const int MaxItems = 400;

    /// <summary>
    ///     The slots a loadout saves. The ID card stays with the job, as does a headset in either ear.
    ///     Ordered for equipping: the jumpsuit and armor first, as pockets, belts and suit storage need them.
    /// </summary>
    public static readonly string[] EquipOrder =
    {
        "jumpsuit",
        "shoes",
        "gloves",
        "outerClothing",
        "head",
        "mask",
        "eyes",
        "neck",
        "belt",
        "back",
        "suitstorage",
        "pocket1",
        "pocket2",
        "ears",
        "ears2",
    };
}
