using Content.Shared.Roles;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared.CMU14.Vendors.Loadouts;

/// <summary>
///     The automated loadout vendor. Players save what they wear as a named loadout,
///     kept between rounds, and later have it packed into a case to put back on. Every item is bought from the
///     ColMarTech vendors around it, so stock, choices and points still apply.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CMULoadoutVendorComponent : Component
{
    /// <summary>The tabs shown, in order. Saved loadouts are filed under one of these.</summary>
    [DataField(required: true), AutoNetworkedField]
    public List<ProtoId<CMULoadoutCategoryPrototype>> Categories = new();

    /// <summary>
    ///     Role vendors: only jobs filed under one of <see cref="Categories"/> can use it.
    ///     False lets any job that passes the access reader use every tab.
    /// </summary>
    [DataField]
    public bool RestrictToCategoryJobs;

    [DataField]
    public CMULoadoutEconomy Economy = CMULoadoutEconomy.Vendors;

    /// <summary>
    ///     How far, in tiles, the ColMarTech vendors it buys from may be. Null is the whole grid.
    ///     Only vendors the user could open themselves are used.
    /// </summary>
    [DataField]
    public float? LinkRange;

    /// <summary>Wait between two kits printed by the same person.</summary>
    [DataField]
    public TimeSpan PrintCooldown = TimeSpan.FromSeconds(150);

    /// <summary>The user must carry an ID card and it must be theirs.</summary>
    [DataField]
    public bool RequireOwnId = true;

    [DataField]
    public SoundSpecifier? PrintSound = new SoundPathSpecifier("/Audio/Machines/machine_vend.ogg");

    [DataField, AutoNetworkedField]
    public Color AccentColor = Color.FromHex("#4972A1");

    /// <summary>The terminal's designation under its title, like the network it is on. Null for none.</summary>
    [DataField, AutoNetworkedField]
    public LocId? Network;
}

/// <summary>
///     A role on the automated loadout vendor's sidebar.
///     Saved loadouts are filed under one category.
///     Adding a faction (INDFOR, a new third party) only needs new categories and vendors in YAML.
/// </summary>
[Prototype("cmuLoadoutCategory")]
public sealed partial class CMULoadoutCategoryPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    /// <summary>
    ///     Jobs filed under this role, every side's and platoon's. Empty means any job, which is what the
    ///     general role uses.
    /// </summary>
    [DataField]
    public List<ProtoId<JobPrototype>> Jobs = new();

    /// <summary>The folding section it is listed under.</summary>
    [DataField(required: true)]
    public LocId Section;
}

/// <summary>
///     A ready-made kit listed at the vendors with its role, to print or save a copy of. Bought like any other.
/// </summary>
[Prototype("cmuDefaultLoadout")]
public sealed partial class CMUDefaultLoadoutPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    /// <summary>The role it is listed under.</summary>
    [DataField(required: true)]
    public ProtoId<CMULoadoutCategoryPrototype> Category;

    /// <summary>The platoon it is for. Players in another don't see it.</summary>
    [DataField(required: true)]
    public string Platoon = string.Empty;

    /// <summary>Shown on the kit, like a player's own note.</summary>
    [DataField]
    public LocId? Note;

    /// <summary>Inventory slot name to the item worn there.</summary>
    [DataField(required: true)]
    public Dictionary<string, CMULoadoutItem> Slots = new();
}

[Serializable, NetSerializable]
public enum CMULoadoutVendorVisuals : byte
{
    State,
}

[Serializable, NetSerializable]
public enum CMULoadoutVendorState : byte
{
    On,
    Off,
}

[Serializable, NetSerializable]
public enum CMULoadoutEconomy : byte
{
    /// <summary>Buy every item from nearby ColMarTech vendors. Missing items are skipped.</summary>
    Vendors,

    /// <summary>Spawn everything for free, for sandbox or generic game modes.</summary>
    Free,
}
