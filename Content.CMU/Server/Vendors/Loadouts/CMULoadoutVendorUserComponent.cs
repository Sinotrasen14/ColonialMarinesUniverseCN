using Content.Shared.CMU14.Vendors.Loadouts;
using Robust.Shared.Network;

namespace Content.Server.CMU14.Vendors.Loadouts;

/// <summary>
///     Per-life loadout vendor state on a person, such as cooldowns.
/// </summary>
[RegisterComponent]
public sealed partial class CMULoadoutVendorUserComponent : Component
{
    /// <summary>Whose saved loadouts are loaded while they have a vendor open.</summary>
    [ViewVariables]
    public NetUserId? User;

    /// <summary>When they can next print a loadout.</summary>
    [DataField]
    public TimeSpan NextPrint;

    /// <summary>When they can next list another player's loadouts, which goes to the database.</summary>
    [DataField]
    public TimeSpan NextImport;

    /// <summary>The kits last listed for them to import from.</summary>
    [ViewVariables]
    public CMUImportList? ImportList;

    /// <summary>A kit fetched by an import and shown to them, saved only once they confirm it.</summary>
    [ViewVariables]
    public CMUPendingImport? PendingImport;
}

/// <summary>Copies of the kits <see cref="Player"/> has saved, listed at this vendor.</summary>
public sealed record CMUImportList(EntityUid Vendor, List<CMUSavedLoadout> Loadouts, string Player);

/// <summary>An import waiting for its preview to be confirmed, at this vendor and under its role.</summary>
public sealed record CMUPendingImport(EntityUid Vendor, CMUSavedLoadout Loadout, string Player);
