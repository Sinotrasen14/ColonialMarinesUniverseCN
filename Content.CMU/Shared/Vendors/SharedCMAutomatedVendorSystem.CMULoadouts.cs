using System.Linq;
using Content.Shared._RMC14.Marines.Squads;
using Content.Shared._RMC14.TacticalMap;
using Content.Shared.Access.Components;
using Content.Shared.CMU14.MedVendorLock;
using Content.Shared.CMU14.Vendors.Loadouts;
using Content.Shared.CMU14.Yautja;
using Content.Shared._RMC14.Marines;
using Content.Shared._RMC14.Construction;
using Content.Shared.Storage.Components;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Vendors;

/// <summary>
///     Buying single vendor entries for the automated loadout vendor. The rules are the menu's own
///     (stock, choices, take-one, points, job, rank and holiday locks) without spawning anything:
///     the loadout vendor builds the items itself and fills containers. Specialist and JO kits and
///     faction-pool vendors are left out, those stay a deliberate trip to the vendor.
/// </summary>
public abstract partial class SharedCMAutomatedVendorSystem
{
    /// <summary>
    ///     Whether <paramref name="user"/> could open <paramref name="vendor"/> and buy from it right now,
    ///     the same checks as opening the menu, without popups.
    /// </summary>
    public bool CMUCanLoadoutBuyFrom(Entity<CMAutomatedVendorComponent> vendor, EntityUid user)
    {
        if (vendor.Comp.UseObjectivePoints ||
            HasComp<YautjaGearRackComponent>(vendor) ||
            CompOrNull<AU14MedVendorDistressLockComponent>(vendor)?.Locked == true ||
            _cmuFoodline.IsClosedForFoodline(vendor, null))
        {
            return false;
        }

        if (vendor.Comp.Hacked)
            return true;

        if (!_skills.HasAllSkills(user, vendor.Comp.RequiredSkills))
            return false;

        if (TryComp(vendor, out AccessReaderComponent? reader) &&
            reader.Enabled &&
            reader.AccessLists.Count > 0)
        {
            foreach (var item in _inventory.GetHandOrInventoryEntities(user))
            {
                if (HasComp<IdCardComponent>(item) &&
                    TryComp(item, out IdCardOwnerComponent? owner) &&
                    owner.Id != user)
                {
                    return false;
                }
            }

            if (!_accessReader.IsAllowed(user, vendor, reader))
                return false;
        }

        if (vendor.Comp.Jobs.Count > 0)
        {
            _mind.TryGetMind(user, out var mindId, out _);
            var vendorUser = CompOrNull<CMVendorUserComponent>(user);
            if (!vendor.Comp.Jobs.Any(job => mindId.Valid && _job.MindHasJobWithId(mindId, job.Id) || vendorUser?.Id == job))
                return false;
        }

        if (vendor.Comp.Ranks.Count > 0)
        {
            if (_rank.GetRank(user) is not { } userRank || !vendor.Comp.Ranks.Contains(userRank))
                return false;
        }

        return true;
    }

    /// <summary>
    ///     What one purchase of this entry hands <paramref name="user"/>: the bundle's or gun case's contents, with
    ///     squad-mapped items resolved for their squad. Adds nothing when the entry can't be bought.
    /// </summary>
    public void CMUGetLoadoutGrants(Entity<CMAutomatedVendorComponent> vendor, EntityUid user, CMVendorSection section, CMVendorEntry entry, List<EntProtoId> grants)
    {
        if (section.SharedSpecLimit != null || section.SharedJOLimit != null)
            return;

        if (!_prototypes.TryIndex(entry.Id, out var entity))
            return;

        for (var i = 0; i < entry.Spawn; i++)
        {
            if (entity.TryComp(out CMVendorBundleComponent? bundle, _compFactory))
            {
                foreach (var bundled in bundle.Bundle)
                {
                    if (CMUMapToSquad(user, bundled) is { } mapped)
                        grants.Add(mapped);
                }
            }
            else if (CMUGetGunCaseContents(entity) is { } cased)
            {
                grants.AddRange(cased);
            }
            else if (CMUMapToSquad(user, entry.Id) is { } mapped)
            {
                grants.Add(mapped);
            }
        }
    }

    /// <summary>
    ///     What always comes in a gun case, for guns that are only sold in one. Null for anything else: only cases are folded
    ///     up once empty, so filled holsters are still themselves.
    /// </summary>
    private List<EntProtoId>? CMUGetGunCaseContents(EntityPrototype entity)
    {
        if (!entity.HasComp<RMCUnfoldCardboardComponent>(_compFactory) ||
            !entity.TryComp(out StorageFillComponent? fill, _compFactory))
        {
            return null;
        }

        var contents = new List<EntProtoId>();
        var hasGun = false;
        foreach (var item in fill.Contents)
        {
            if (item.PrototypeId is not { } id || item.SpawnProbability < 1f || item.GroupId != null)
                continue;

            hasGun |= _prototypes.TryIndex(id, out var held) && held.HasComp<GunComponent>(_compFactory);
            for (var i = 0; i < Math.Max(1, item.Amount); i++)
            {
                contents.Add(id);
            }
        }

        return hasGun ? contents : null;
    }

    /// <summary>
    ///     Pays for one purchase of an entry, as if bought from the menu, but spawns nothing. Says why not when it is
    ///     refused, which changes nothing. Server only.
    /// </summary>
    /// <param name="ledger">
    ///     For estimating a whole kit: nothing is paid, only set aside here, and what is set aside already counts as spent.
    /// </param>
    public CMULoadoutShortage CMUTryLoadoutBuy(Entity<CMAutomatedVendorComponent> vendor, EntityUid actor, int sectionIndex, int entryIndex,
        CMULoadoutLedger? ledger = null)
    {
        var shortage = CMUCheckLoadoutBuy(vendor, actor, sectionIndex, entryIndex, ledger);
        if (shortage != CMULoadoutShortage.None)
            return shortage;

        var section = vendor.Comp.Sections[sectionIndex];
        var entry = section.Entries[entryIndex];
        if (ledger == null)
        {
            CMUPayLoadoutBuy(vendor, actor, section, entry);
            return CMULoadoutShortage.None;
        }

        var pointsType = vendor.Comp.PointsType ?? string.Empty;
        if (entry.Points is { } points)
            ledger.Points[pointsType] = ledger.Points.GetValueOrDefault(pointsType) + points;

        if (entry.MaxPerUser != null)
            ledger.Purchases[entry.Id.Id] = ledger.Purchases.GetValueOrDefault(entry.Id.Id) + entry.Spawn;

        if (section.TakeAll is { } takeAll)
            ledger.TakeAll.Add((takeAll, entry.Id));

        if (section.TakeOne is { } takeOne)
            ledger.TakeOne.Add(takeOne);

        if ((entry.Choices ?? section.Choices) is { } choice)
            ledger.Choices[choice.Id] = ledger.Choices.GetValueOrDefault(choice.Id) + 1;

        var stock = (vendor.Owner, sectionIndex, entryIndex);
        if (entry.Amount != null)
            ledger.Stock[stock] = ledger.Stock.GetValueOrDefault(stock) + 1;

        return CMULoadoutShortage.None;
    }

    /// <summary>The checks of a menu purchase, less what <paramref name="ledger"/> already set aside. None when it would go through.</summary>
    private CMULoadoutShortage CMUCheckLoadoutBuy(Entity<CMAutomatedVendorComponent> vendor, EntityUid actor, int sectionIndex, int entryIndex, CMULoadoutLedger? ledger)
    {
        var comp = vendor.Comp;
        if (sectionIndex < 0 || sectionIndex >= comp.Sections.Count)
            return CMULoadoutShortage.Restricted;

        var section = comp.Sections[sectionIndex];
        if (entryIndex < 0 || entryIndex >= section.Entries.Count)
            return CMULoadoutShortage.Restricted;

        var entry = section.Entries[entryIndex];
        if (section.SharedSpecLimit != null ||
            section.SharedJOLimit != null ||
            comp.UseObjectivePoints ||
            !_prototypes.HasIndex(entry.Id))
        {
            return CMULoadoutShortage.Restricted;
        }

        if (section.Jobs.Count > 0 &&
            (!_mind.TryGetMind(actor, out var mindId, out _) || !section.Jobs.Any(job => _job.MindHasJobWithId(mindId, job.Id))))
        {
            return CMULoadoutShortage.Restricted;
        }

        if (section.Ranks.Count > 0)
        {
            if (_rank.GetRank(actor) is not { } userRank || !section.Ranks.Contains(userRank))
                return CMULoadoutShortage.Restricted;
        }

        if (section.Holidays.Count > 0 && !section.Holidays.Any(holiday => _rmcHoliday.IsActiveHoliday(holiday)))
            return CMULoadoutShortage.Restricted;

        if (entry.Amount is { } amount && amount - (ledger?.Stock.GetValueOrDefault((vendor.Owner, sectionIndex, entryIndex)) ?? 0) <= 0)
            return CMULoadoutShortage.OutOfStock;

        var user = CompOrNull<CMVendorUserComponent>(actor);

        if (entry.Points is { } points &&
            (user == null || CMUGetPoints(actor, comp.PointsType) - (ledger?.Points.GetValueOrDefault(comp.PointsType ?? string.Empty) ?? 0) < points))
        {
            return CMULoadoutShortage.Points;
        }

        if (entry.MaxPerUser is { } maxPerUser &&
            (user?.PurchaseCounts.GetValueOrDefault(entry.Id.Id) ?? 0) + (ledger?.Purchases.GetValueOrDefault(entry.Id.Id) ?? 0) + entry.Spawn > maxPerUser)
        {
            return CMULoadoutShortage.Limit;
        }

        if (section.TakeAll is { } takeAll &&
            (user != null && user.TakeAll.Contains((takeAll, entry.Id)) || ledger != null && ledger.TakeAll.Contains((takeAll, entry.Id))))
        {
            return CMULoadoutShortage.Limit;
        }

        if (section.TakeOne is { } takeOne &&
            (user != null && user.TakeOne.Contains(takeOne) || ledger != null && ledger.TakeOne.Contains(takeOne)))
        {
            return CMULoadoutShortage.Limit;
        }

        var choices = entry.Choices ?? section.Choices;
        if (choices is { } choice)
        {
            if (user?.ChoiceWhitelist is { } whitelist && !whitelist.Contains(choice.Id))
                return CMULoadoutShortage.Restricted;

            if ((user?.Choices.GetValueOrDefault(choice.Id) ?? 0) + (ledger?.Choices.GetValueOrDefault(choice.Id) ?? 0) >= choice.Amount)
                return CMULoadoutShortage.Limit;
        }

        return CMULoadoutShortage.None;
    }

    /// <summary>How many points of one kind the user has to spend. A null <paramref name="type"/> is the usual points.</summary>
    public int CMUGetPoints(EntityUid user, string? type)
    {
        if (!TryComp(user, out CMVendorUserComponent? comp))
            return 0;

        return type == null ? comp.Points : comp.ExtraPoints?.GetValueOrDefault(type) ?? 0;
    }

    /// <summary>Pays for a purchase <see cref="CMUCheckLoadoutBuy"/> allowed.</summary>
    private void CMUPayLoadoutBuy(Entity<CMAutomatedVendorComponent> vendor, EntityUid actor, CMVendorSection section, CMVendorEntry entry)
    {
        var comp = vendor.Comp;
        var user = CompOrNull<CMVendorUserComponent>(actor);
        var choices = entry.Choices ?? section.Choices;
        if (section.TakeAll != null || section.TakeOne != null || choices != null || entry.MaxPerUser != null)
            user ??= EnsureComp<CMVendorUserComponent>(actor);

        if (section.TakeAll is { } takeAllKey)
            user!.TakeAll.Add((takeAllKey, entry.Id));

        if (section.TakeOne is { } takeOneKey)
            user!.TakeOne.Add(takeOneKey);

        if (choices is { } paidChoice)
            user!.Choices[paidChoice.Id] = user.Choices.GetValueOrDefault(paidChoice.Id) + 1;

        if (entry.Points is { } cost)
        {
            if (comp.PointsType == null)
                user!.Points -= cost;
            else if (user!.ExtraPoints != null)
                user.ExtraPoints[comp.PointsType] = CMUGetPoints(actor, comp.PointsType) - cost;
        }

        if (entry.MaxPerUser != null)
            user!.PurchaseCounts[entry.Id.Id] = user.PurchaseCounts.GetValueOrDefault(entry.Id.Id) + entry.Spawn;

        if (user != null)
            Dirty(actor, user);

        if (entry.Amount != null)
        {
            var stock = entry;
            if (entry.Box is { } box)
            {
                foreach (var stockSection in comp.Sections)
                {
                    foreach (var stockEntry in stockSection.Entries)
                    {
                        if (stockEntry.Id == box)
                            stock = stockEntry;
                    }
                }
            }

            // entries are records, so compare references, not values
            stock.Amount -= ReferenceEquals(stock, entry) ? 1 : GetBoxRemoveAmount(entry);
            Dirty(vendor);
            AmountUpdated(vendor, stock);
        }

        CMUApplyLoadoutPurchaseEffects(actor, entry);
    }

    /// <summary>The role name, prefix, map blip and user components a menu purchase grants.</summary>
    private void CMUApplyLoadoutPurchaseEffects(EntityUid actor, CMVendorEntry entry)
    {
        if (entry.GiveSquadRoleName != null || entry.GiveIcon != null)
        {
            var overrideComp = EnsureComp<RMCVendorRoleOverrideComponent>(actor);
            overrideComp.GiveSquadRoleName = entry.GiveSquadRoleName;
            overrideComp.IsAppendSquadRoleName = entry.IsAppendSquadRoleName;
            overrideComp.GiveIcon = entry.GiveIcon;
            Dirty(actor, overrideComp);

            _squads.UpdateSquadTitle(actor);
        }

        if (entry.GiveMapBlip != null)
        {
            var mapBlip = EnsureComp<MapBlipIconOverrideComponent>(actor);
            mapBlip.Icon = entry.GiveMapBlip;
            Dirty(actor, mapBlip);
        }

        if (entry.GivePrefix != null)
        {
            var jobPrefix = EnsureComp<JobPrefixComponent>(actor);
            if (entry.IsAppendPrefix)
                jobPrefix.AdditionalPrefix = entry.GivePrefix;
            else
                jobPrefix.Prefix = entry.GivePrefix.Value;

            Dirty(actor, jobPrefix);
        }

        ApplyVendUserChanges(entry.Id, actor);
    }

    /// <summary>The squad's own version of a squad-mapped item, as <see cref="Vend"/> picks it.</summary>
    private EntProtoId? CMUMapToSquad(EntityUid user, EntProtoId proto)
    {
        if (!_prototypes.TryIndex(proto, out var entity) ||
            !entity.TryComp(out CMVendorMapToSquadComponent? mapTo, _compFactory))
        {
            return proto;
        }

        if (TryComp(user, out SquadMemberComponent? member) &&
            member.Squad is { } squad &&
            CompOrNull<MetaDataComponent>(squad)?.EntityPrototype is { } squadPrototype &&
            mapTo.Map.TryGetValue(squadPrototype.ID, out var mapped))
        {
            return mapped;
        }

        return mapTo.Default;
    }
}

/// <summary>
///     What an estimate of a whole kit has already set aside, so each later item is checked against what
///     would be left: points by points type (empty for the main pool), stock by entry, choices, take-one
///     and take-all picks and per-user limits.
/// </summary>
public sealed class CMULoadoutLedger
{
    public readonly Dictionary<string, int> Points = new();
    public readonly Dictionary<(EntityUid Vendor, int Section, int Entry), int> Stock = new();
    public readonly Dictionary<string, int> Choices = new();
    public readonly Dictionary<string, int> Purchases = new();
    public readonly HashSet<(string, EntProtoId)> TakeAll = new();
    public readonly HashSet<string> TakeOne = new();
}
