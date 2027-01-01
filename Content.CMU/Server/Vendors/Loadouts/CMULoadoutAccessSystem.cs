using Content.Shared._RMC14.Marines;
using Content.Shared._RMC14.Marines.Squads;
using Content.Shared._RMC14.Vendors;
using Content.Shared.Access.Components;
using Content.Shared.Administration.Managers;
using Content.Shared.CMU14.Round.Roles;
using Content.Shared.CMU14.Vendors.Loadouts;
using Content.Shared.Ghost.Components;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Roles;
using Content.Shared.Roles.Jobs;
using Content.Server.CMU14.Round;
using Robust.Shared.Prototypes;

namespace Content.Server.CMU14.Vendors.Loadouts;

/// <summary>
///     What the loadout vendor asks about a person: their faction, their job's tabs and whether they
///     carry their own ID card.
/// </summary>
public sealed partial class CMULoadoutAccessSystem : EntitySystem
{
    [Dependency] private ISharedAdminManager _admin = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedJobSystem _job = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private PlatoonSpawnRuleSystem _platoons = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    /// <summary>
    ///     The user's label for saved loadouts: the platoon holding their side (USCM, HAZOPS, UPP...), as most
    ///     platoons share the plain GOVFOR jobs, else their job's faction.
    /// </summary>
    public string? GetFaction(EntityUid user)
    {
        return GetPlatoon(user) ?? GetJobFaction(user);
    }

    /// <summary>The platoon holding the user's side, null when there is none.</summary>
    public string? GetPlatoon(EntityUid user)
    {
        var platoon = GetSide(user) switch
        {
            "GOVFOR" => _platoons.SelectedGovforPlatoon,
            "OPFOR" => _platoons.SelectedOpforPlatoon,
            _ => null,
        };

        return platoon?.ID.ToUpperInvariant();
    }

    /// <summary>The side the user fights for: everyone on it can see each other's public loadouts.</summary>
    public string? GetSide(EntityUid user)
    {
        if (GetJob(user) is { } jobId && _prototypes.TryIndex(jobId, out var job) && job.RoundSide is RoundJobSide.Govfor or RoundJobSide.Opfor)
            return job.RoundSide.ToString().ToUpperInvariant();

        return GetJobFaction(user);
    }

    /// <summary>
    ///     Their job's round force (GOVFOR, OPFOR, UPP, WY...), else its side, else the faction on their
    ///     marine record.
    /// </summary>
    private string? GetJobFaction(EntityUid user)
    {
        if (GetJob(user) is { } jobId && _prototypes.TryIndex(jobId, out var job))
        {
            if (!string.IsNullOrEmpty(job.RoundForce))
                return job.RoundForce.ToUpperInvariant();

            if (job.RoundSide != RoundJobSide.None)
                return job.RoundSide.ToString().ToUpperInvariant();
        }

        return CompOrNull<MarineComponent>(user)?.Faction is { Length: > 0 } faction
            ? faction.ToUpperInvariant()
            : null;
    }

    public ProtoId<JobPrototype>? GetJob(EntityUid user)
    {
        if (_mind.TryGetMind(user, out var mindId, out _) &&
            _job.MindTryGetJobId(mindId, out var job) &&
            job != null)
        {
            return job;
        }

        return CompOrNull<CMVendorUserComponent>(user)?.Id;
    }

    /// <summary>An admin's ghost. Imaginary friends are ghosts that can use things too, but they are players.</summary>
    public bool IsAdminGhost(EntityUid user)
    {
        return TryComp(user, out GhostComponent? ghost) && ghost.CanGhostInteract && _admin.IsAdmin(user, includeDeAdmin: true);
    }

    public bool IsInCategory(EntityUid user, ProtoId<CMULoadoutCategoryPrototype> category)
    {
        if (!_prototypes.TryIndex(category, out var proto))
            return false;

        if (proto.Jobs.Count == 0)
            return true;

        return GetJob(user) is { } job && proto.Jobs.Contains(job);
    }

    /// <summary>The tabs of <paramref name="categories"/> the user's job is filed under, general tabs last.</summary>
    public List<string> GetUserCategories(EntityUid user, List<ProtoId<CMULoadoutCategoryPrototype>> categories)
    {
        var job = GetJob(user);
        var specific = new List<string>();
        var general = new List<string>();
        foreach (var category in categories)
        {
            if (!_prototypes.TryIndex(category, out var proto))
                continue;

            if (proto.Jobs.Count == 0)
                general.Add(category);
            else if (job is { } userJob && proto.Jobs.Contains(userJob))
                specific.Add(category);
        }

        specific.AddRange(general);
        return specific;
    }

    /// <summary>
    ///     Refuses anyone not carrying an ID card registered to them. Like the ColMarTech vendors,
    ///     carrying someone else's card is refused too.
    /// </summary>
    public bool HasOwnId(EntityUid user)
    {
        var found = false;
        foreach (var item in _inventory.GetHandOrInventoryEntities(user))
        {
            if (!HasComp<IdCardComponent>(item))
                continue;

            if (TryComp(item, out IdCardOwnerComponent? owner) && owner.Id != user)
                return false;

            found = true;
        }

        return found;
    }
}
