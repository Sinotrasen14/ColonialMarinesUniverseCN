using Robust.Shared.Serialization;

namespace Content.Shared.CMU14.Vendors.Loadouts;

[Serializable, NetSerializable]
public enum CMULoadoutVendorUi : byte
{
    Key,
}

[Serializable, NetSerializable]
public sealed class CMULoadoutSummary(string category, string name, int items, string? faction = null, bool isPublic = false, bool pinned = false)
{
    public readonly string Category = category;
    public readonly string Name = name;
    public readonly int Items = items;

    /// <summary>The faction it was saved under, see <see cref="CMUSavedLoadout.Faction"/>.</summary>
    public readonly string? Faction = faction;

    /// <summary>The user made it public this round, so others on their side can use it.</summary>
    public readonly bool Public = isPublic;

    /// <inheritdoc cref="CMUSavedLoadout.Pinned"/>
    public readonly bool Pinned = pinned;
}

/// <summary>
///     A loadout another player made public this round, or a default kit. Only sent to players on the same side,
///     or in the platoon it is for, at a vendor that has its role.
/// </summary>
[Serializable, NetSerializable]
public sealed class CMUPublicLoadoutSummary(int id, string category, string name, int items, string owner, string? faction, bool isDefault = false)
{
    /// <summary>Stands for the loadout for the rest of the round; player IDs never reach clients.</summary>
    public readonly int Id = id;

    public readonly string Category = category;
    public readonly string Name = name;
    public readonly int Items = items;

    /// <summary>The character name of who shared it, as of when they last shared it.</summary>
    public readonly string Owner = owner;

    public readonly string? Faction = faction;

    /// <summary>A <see cref="CMUDefaultLoadoutPrototype"/>, which nobody shared.</summary>
    public readonly bool Default = isDefault;
}

/// <summary>
///     The user's own saved loadouts. Sent to that user only, since BUI state is shared by everyone
///     looking at the same vendor.
/// </summary>
[Serializable, NetSerializable]
public sealed class CMULoadoutVendorListMsg(
    bool loaded,
    List<CMULoadoutSummary> loadouts,
    List<string> userCategories,
    TimeSpan nextPrint,
    int linked = -1,
    string? faction = null,
    List<CMUPublicLoadoutSummary>? publicLoadouts = null) : BoundUserInterfaceMessage
{
    /// <summary>False while the saved loadouts are still being read from the database.</summary>
    public readonly bool Loaded = loaded;
    public readonly List<CMULoadoutSummary> Loadouts = loadouts;

    /// <summary>The vendor's roles this user's job is filed under, to open on.</summary>
    public readonly List<string> UserCategories = userCategories;

    public readonly TimeSpan NextPrint = nextPrint;

    /// <summary>Gear vendors the loadouts are bought from, or -1 when the vendor stocks itself.</summary>
    public readonly int Linked = linked;

    /// <summary>The user's own platoon or faction, to mark loadouts saved under another.</summary>
    public readonly string? Faction = faction;

    /// <summary>Default kits, then loadouts other players made public this round, that this user can print.</summary>
    public readonly List<CMUPublicLoadoutSummary> Public = publicLoadouts ?? new();

    /// <summary>Whether a loadout saved as <paramref name="faction"/> is from the user's own platoon.</summary>
    public bool IsNative(string? faction)
    {
        return faction == null || string.Equals(faction, Faction, StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>The full contents of one loadout, for the loadout viewer.</summary>
[Serializable, NetSerializable]
public sealed class CMULoadoutVendorViewMsg(CMUSavedLoadout loadout, bool isPublic = false, CMULoadoutStock? stock = null)
    : BoundUserInterfaceMessage
{
    public readonly CMUSavedLoadout Loadout = loadout;

    /// <summary>What the linked gear vendors could supply now; null at a vendor that supplies everything.</summary>
    public readonly CMULoadoutStock? Stock = stock;

    /// <summary>The user made it public this round.</summary>
    public readonly bool Public = isPublic;
}

/// <summary>The full contents of a default kit or a loadout another player made public, for the loadout viewer.</summary>
[Serializable, NetSerializable]
public sealed class CMULoadoutVendorPublicViewMsg(int id, string? owner, CMUSavedLoadout loadout, CMULoadoutStock? stock = null)
    : BoundUserInterfaceMessage
{
    public readonly int Id = id;

    /// <summary>Who shared it; null for a default kit.</summary>
    public readonly string? Owner = owner;
    public readonly CMUSavedLoadout Loadout = loadout;

    /// <inheritdoc cref="CMULoadoutVendorViewMsg.Stock"/>
    public readonly CMULoadoutStock? Stock = stock;
}

/// <summary>An estimate of how many of a kit's items the linked gear vendors could supply right now.</summary>
[Serializable, NetSerializable]
public sealed class CMULoadoutStock(int available, int total, Dictionary<string, CMULoadoutSwap>? swaps = null,
    Dictionary<int, CMULoadoutShortage>? missing = null, List<CMULoadoutCost>? costs = null)
{
    public readonly int Available = available;
    public readonly int Total = total;

    /// <summary>Worn items nobody here stocks, and what could be issued instead.</summary>
    public readonly Dictionary<string, CMULoadoutSwap> Swaps = swaps ?? new();

    /// <summary>Why items can't be supplied, by their place in <see cref="CMUSavedLoadout.Flatten"/>.</summary>
    public readonly Dictionary<int, CMULoadoutShortage> Missing = missing ?? new();

    /// <summary>The vendor points the kit costs; empty when it is free.</summary>
    public readonly List<CMULoadoutCost> Costs = costs ?? new();
}

/// <summary>
///     Points of one kind a kit costs, and how many the user has. The kind is a vendor's pointsType, null for
///     the usual points.
/// </summary>
[Serializable, NetSerializable]
public sealed record CMULoadoutCost(string? Type, int Cost, int Have);

/// <summary>
///     Why an item can't be supplied. In order of how near the user is to getting it: when several vendors
///     refuse for different reasons, the highest is shown.
/// </summary>
[Serializable, NetSerializable]
public enum CMULoadoutShortage : byte
{
    None,

    /// <summary>What it goes inside can't be supplied.</summary>
    Container,

    /// <summary>The prototype no longer exists.</summary>
    Gone,

    /// <summary>An attachment the weapon chosen in place of its own can't take.</summary>
    Unfit,

    /// <summary>No linked vendor sells it.</summary>
    NotStocked,

    /// <summary>For another job, rank or occasion.</summary>
    Restricted,
    OutOfStock,

    /// <summary>The user already took as many as they are allowed, in this kit or before.</summary>
    Limit,
    Points,
}

/// <summary>What stands in for a worn item nobody here stocks.</summary>
[Serializable, NetSerializable]
public sealed class CMULoadoutSwap(string? issued, List<string> options, bool chosen = false)
{
    /// <summary>What would be issued; null when nothing is close enough to pick unasked.</summary>
    public readonly string? Issued = issued;

    /// <summary>What the player could have instead, closest first.</summary>
    public readonly List<string> Options = options;

    /// <summary>The player chose <see cref="Issued"/>, rather than it being the closest match.</summary>
    public readonly bool Chosen = chosen;
}

/// <summary>
///     Chooses what stands in for <see cref="Wanted"/> at vendors like these, in all of the user's
///     loadouts from now on. A null <see cref="Issued"/> goes back to the closest match.
/// </summary>
[Serializable, NetSerializable]
public sealed class CMULoadoutVendorReplaceMsg(string category, string wanted, string? issued) : BoundUserInterfaceMessage
{
    public readonly string Category = category;
    public readonly string Wanted = wanted;
    public readonly string? Issued = issued;
}

[Serializable, NetSerializable]
public abstract class CMULoadoutVendorTargetMsg(string category, string name) : BoundUserInterfaceMessage
{
    public readonly string Category = category;
    public readonly string Name = name;
}

/// <summary>Save what the user wears as a new loadout.</summary>
[Serializable, NetSerializable]
public sealed class CMULoadoutVendorSaveMsg(string category, string name) : CMULoadoutVendorTargetMsg(category, name);

/// <summary>Open the loadout viewer on a loadout.</summary>
[Serializable, NetSerializable]
public sealed class CMULoadoutVendorSelectMsg(string category, string name) : CMULoadoutVendorTargetMsg(category, name);

[Serializable, NetSerializable]
public sealed class CMULoadoutVendorPrintMsg(string category, string name, bool topUp = false) : CMULoadoutVendorTargetMsg(category, name)
{
    /// <summary>Only what the user isn't already carrying.</summary>
    public readonly bool TopUp = topUp;
}

/// <summary>Replace a loadout with what the user wears now.</summary>
[Serializable, NetSerializable]
public sealed class CMULoadoutVendorOverwriteMsg(string category, string name) : CMULoadoutVendorTargetMsg(category, name);

[Serializable, NetSerializable]
public sealed class CMULoadoutVendorDeleteMsg(string category, string name) : CMULoadoutVendorTargetMsg(category, name);

[Serializable, NetSerializable]
public sealed class CMULoadoutVendorMoveMsg(string category, string name, bool up) : CMULoadoutVendorTargetMsg(category, name)
{
    public readonly bool Up = up;
}

/// <summary>Keeps one of the user's loadouts at the top of its list, or lets it go.</summary>
[Serializable, NetSerializable]
public sealed class CMULoadoutVendorPinMsg(string category, string name, bool pinned) : CMULoadoutVendorTargetMsg(category, name)
{
    public readonly bool Pinned = pinned;
}

/// <summary>Gives one of the user's loadouts a new name in the same tab.</summary>
[Serializable, NetSerializable]
public sealed class CMULoadoutVendorRenameMsg(string category, string name, string newName) : CMULoadoutVendorTargetMsg(category, name)
{
    public readonly string NewName = newName;
}

/// <summary>
///     Takes one item out of a loadout, with what is inside it, by its place in <see cref="CMUSavedLoadout.Flatten"/>.
///     <see cref="Items"/> is how many it had when the user looked, so an outdated view changes nothing.
/// </summary>
[Serializable, NetSerializable]
public sealed class CMULoadoutVendorRemoveItemMsg(string category, string name, int items, int place)
    : CMULoadoutVendorTargetMsg(category, name)
{
    public readonly int Items = items;
    public readonly int Place = place;
}

/// <summary>Writes the note on a loadout; empty clears it.</summary>
[Serializable, NetSerializable]
public sealed class CMULoadoutVendorNoteMsg(string category, string name, string note) : CMULoadoutVendorTargetMsg(category, name)
{
    public readonly string Note = note;
}

/// <summary>Saves a second copy of one of the user's loadouts under <see cref="Role"/>, one of the vendor's.</summary>
[Serializable, NetSerializable]
public sealed class CMULoadoutVendorDuplicateMsg(string category, string name, string role, string newName)
    : CMULoadoutVendorTargetMsg(category, name)
{
    public readonly string Role = role;
    public readonly string NewName = newName;
}

/// <summary>Makes one of the user's loadouts public for the rest of the round, or private again.</summary>
[Serializable, NetSerializable]
public sealed class CMULoadoutVendorSetPublicMsg(string category, string name, bool isPublic) : CMULoadoutVendorTargetMsg(category, name)
{
    public readonly bool Public = isPublic;
}

[Serializable, NetSerializable]
public abstract class CMULoadoutVendorPublicTargetMsg(int id) : BoundUserInterfaceMessage
{
    public readonly int Id = id;
}

/// <summary>Open the loadout viewer on a public loadout.</summary>
[Serializable, NetSerializable]
public sealed class CMULoadoutVendorPublicSelectMsg(int id) : CMULoadoutVendorPublicTargetMsg(id);

/// <summary>Print a public loadout, bought the same way as one's own.</summary>
[Serializable, NetSerializable]
public sealed class CMULoadoutVendorPublicPrintMsg(int id, bool topUp = false) : CMULoadoutVendorPublicTargetMsg(id)
{
    /// <inheritdoc cref="CMULoadoutVendorPrintMsg.TopUp"/>
    public readonly bool TopUp = topUp;
}

/// <summary>Save a copy of a public loadout into the user's own, in the same tab.</summary>
[Serializable, NetSerializable]
public sealed class CMULoadoutVendorPublicCopyMsg(int id) : CMULoadoutVendorPublicTargetMsg(id);

/// <summary>Ask for the kits a player has saved, by their username.</summary>
[Serializable, NetSerializable]
public sealed class CMULoadoutVendorImportMsg(string player) : BoundUserInterfaceMessage
{
    public readonly string Player = player;
}

/// <summary>The kits <see cref="Player"/> has saved under this vendor's roles, to pick one to import.</summary>
[Serializable, NetSerializable]
public sealed class CMULoadoutVendorImportListMsg(string player, List<CMULoadoutSummary> loadouts) : BoundUserInterfaceMessage
{
    public readonly string Player = player;
    public readonly List<CMULoadoutSummary> Loadouts = loadouts;
}

/// <summary>Look over one of the kits last listed with <see cref="CMULoadoutVendorImportListMsg"/>.</summary>
[Serializable, NetSerializable]
public sealed class CMULoadoutVendorImportPickMsg(string category, string name) : CMULoadoutVendorTargetMsg(category, name);

/// <summary>The kit an import from <see cref="Player"/> would add, shown in the viewer before anything is saved.</summary>
[Serializable, NetSerializable]
public sealed class CMULoadoutVendorImportPreviewMsg(CMUSavedLoadout loadout, string player)
    : BoundUserInterfaceMessage
{
    public readonly CMUSavedLoadout Loadout = loadout;
    public readonly string Player = player;
}

/// <summary>Saves the kit last previewed with <see cref="CMULoadoutVendorImportPreviewMsg"/>.</summary>
[Serializable, NetSerializable]
public sealed class CMULoadoutVendorImportConfirmMsg : BoundUserInterfaceMessage;
