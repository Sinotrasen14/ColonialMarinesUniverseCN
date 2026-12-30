using System.Linq;
using System.Text;
using Content.Shared._RMC14.Attachable.Components;
using Content.Shared._RMC14.Attachable.Systems;
using Content.Shared._RMC14.Inventory;
using Content.Shared._RMC14.Item;
using Content.Shared._RMC14.Storage;
using Content.Shared._RMC14.UniformAccessories;
using Content.Shared._RMC14.Vendors;
using Content.Shared._RMC14.Visor;
using Content.Shared._RMC14.Webbing;
using Content.Shared.Clothing.Components;
using Content.Shared.CMU14.Marines.Roles.Ranks;
using Content.Shared.CMU14.Vendors;
using Content.Shared.CMU14.Vendors.Loadouts;
using Content.Shared.Containers;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Light.Components;
using Content.Shared.Paper;
using Content.Shared.Radio.Components;
using Content.Shared.Stacks;
using Content.Shared.Storage;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Tag;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server.CMU14.Vendors.Loadouts;

/// <summary>
///     Turns what a person wears into a <see cref="CMUSavedLoadout"/> and back.
/// </summary>
/// <remarks>
///     When rebuilding, an item that comes inside another one for free (a rifle's magazine,
///     a pouch's flares) is kept and costs nothing. Whatever is still missing is bought from the linked
///     ColMarTech vendors. Worn gear nobody stocks is swapped for the closest match they do, guns for the one
///     the player chose, and anything else is left out and reported. Unused free contents are
///     reused elsewhere in the same loadout before being deleted, which also covers webbing: its contents
///     move into the uniform it is attached to.
/// </remarks>
public sealed partial class CMULoadoutBuilderSystem : EntitySystem
{
    [Dependency] private AttachableHolderSystem _attachableHolder = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private CMULoadoutAccessSystem _access = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private ItemSlotsSystem _itemSlots = default!;
    [Dependency] private MetaDataSystem _metaData = default!;
    [Dependency] private PaperSystem _paper = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedStackSystem _stack = default!;
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private SharedCMAutomatedVendorSystem _vendors = default!;
    [Dependency] private SharedWebbingSystem _webbing = default!;

    /// <summary>Chambered rounds are part of the gun's state, not gear.</summary>
    private const string ChamberContainer = "gun_chamber";

    private static readonly ProtoId<TagPrototype> PillBottleTag = "PillCanister";
    private static readonly ProtoId<TagPrototype> PillPacketTag = "PillPacket";

    private static readonly EntProtoId KitPrototype = "CMULoadoutKitCase";
    private static readonly EntProtoId ListPrototype = "Paper";

    /// <summary>Cells in one row of the case's window, one item to a cell.</summary>
    private const int Columns = 5;

    #region Capture

    /// <summary>Records what <paramref name="user"/> wears in the saved slots.</summary>
    public Dictionary<string, CMULoadoutItem> Capture(EntityUid user)
    {
        var slots = new Dictionary<string, CMULoadoutItem>();
        var budget = CMULoadoutSlots.MaxItems;
        foreach (var slot in CMULoadoutSlots.EquipOrder)
        {
            // Headsets stay with the job, whichever ear they are in.
            if (!_inventory.TryGetSlotEntity(user, slot, out var worn) || HasComp<HeadsetComponent>(worn))
                continue;

            if (CaptureItem(worn.Value, null, 0, ref budget) is { } item)
                slots[slot] = item;
        }

        return slots;
    }

    private CMULoadoutItem? CaptureItem(EntityUid uid, string? container, int depth, ref int budget)
    {
        if (budget <= 0 ||
            MetaData(uid).EntityPrototype is not { } prototype ||
            HasComp<AttachedClothingComponent>(uid))
        {
            return null;
        }

        budget--;
        var item = new CMULoadoutItem { Proto = prototype.ID, Container = container };

        if (TryComp(uid, out StackComponent? stack))
            item.Count = stack.Count;

        if (container != null &&
            _container.TryGetContainingContainer(uid, out var parent) &&
            TryComp(parent.Owner, out StorageComponent? storage) &&
            storage.StoredItems.TryGetValue(uid, out var location))
        {
            item.X = location.Position.X;
            item.Y = location.Position.Y;
            item.Dir = (byte) location.Direction;
        }

        if (depth >= CMULoadoutSlots.MaxDepth || !TryComp(uid, out ContainerManagerComponent? manager))
            return item;

        if (IsFilled(uid, manager, prototype.ID))
        {
            item.Filled = true;
            return item;
        }

        foreach (var (id, contained) in manager.Containers)
        {
            if (IsIgnoredContainer(uid, id))
                continue;

            foreach (var child in contained.ContainedEntities)
            {
                if (!HasComp<ItemComponent>(child) || IsLoadedRound(child, uid))
                    continue;

                if (CaptureItem(child, id, depth + 1, ref budget) is { } captured)
                    (item.Contents ??= new List<CMULoadoutItem>()).Add(captured);
            }
        }

        return item;
    }

    /// <summary>
    ///     A pill bottle or packet, flare pouch or flare pack holding exactly what it comes with. One with a mix of the player's own isn't.
    ///     A meal is with anything left in it.
    /// </summary>
    private bool IsFilled(EntityUid uid, ContainerManagerComponent manager, string proto)
    {
        if (!ComesFilled(proto))
            return false;

        if (IsMeal(proto))
            return manager.Containers.Values.Any(c => c.ContainedEntities.Any(HasComp<ItemComponent>));

        var left = new Dictionary<string, int>(DefaultContents(proto));
        foreach (var held in manager.Containers.Values.SelectMany(c => c.ContainedEntities))
        {
            if (!HasComp<ItemComponent>(held))
                continue;

            if (MetaData(held).EntityPrototype?.ID is not { } id || left.GetValueOrDefault(id) <= 0)
                return false;

            left[id]--;
        }

        return left.Values.All(count => count == 0);
    }

    /// <summary>A field ration. No two hold the same food, so what is in one is never asked for.</summary>
    private bool IsMeal(string proto)
    {
        return Has<MRERequireOpenBeforeStorageComponent>(proto);
    }

    /// <summary>
    ///     Makes every meal in a loadout a whole one: those saved when their food was still listed, and those saved eaten, as
    ///     nobody wants an empty packet back.
    /// </summary>
    public void CompactMeals(CMUSavedLoadout loadout)
    {
        foreach (var item in loadout.Flatten().ToList())
        {
            if (!IsMeal(item.Proto))
                continue;

            item.Contents = null;
            item.Filled = true;
        }
    }

    /// <summary>A meal, a pill bottle or packet that comes with pills, or a flare pouch or pack that comes with flares.</summary>
    private bool ComesFilled(string proto)
    {
        if (IsMeal(proto))
            return true;

        if (!_prototypes.TryIndex<EntityPrototype>(proto, out var prototype))
            return false;

        var factory = EntityManager.ComponentFactory;
        var pills = prototype.TryComp(out TagComponent? tag, factory) && (_tags.HasTag(tag, PillBottleTag) || _tags.HasTag(tag, PillPacketTag));
        if (!pills && !prototype.HasComp<CMItemSlotsComponent>(factory))
            return false;

        var contents = DefaultContents(proto);
        return contents.Count > 0 && (pills || contents.Keys.All(Has<ExpendableLightComponent>));
    }

    /// <summary>
    ///     Containers holding an item's own state rather than gear: loose ammo inside magazines and guns,
    ///     the chambered round, and hoods that belong to their suit.
    /// </summary>
    private bool IsIgnoredContainer(EntityUid owner, string id)
    {
        if (id == ChamberContainer)
            return true;

        if (TryComp(owner, out BallisticAmmoProviderComponent? ballistic) && ballistic.Container?.ID == id)
            return true;

        if (TryComp(owner, out RevolverAmmoProviderComponent? revolver) && revolver.AmmoContainer?.ID == id)
            return true;

        if (TryComp(owner, out ToggleableClothingComponent? toggleable) && toggleable.ContainerId == id)
            return true;

        return false;
    }

    /// <summary>
    ///     A round in a gun or magazine is part of its state, and comes with it. Flares and shells in a pouch's or
    ///     a box's slots are gear. Loadouts saved before this was checked still list some rounds.
    /// </summary>
    private bool IsLoadedRound(string proto, string parent)
    {
        var factory = EntityManager.ComponentFactory;
        return _prototypes.TryIndex<EntityPrototype>(proto, out var round) &&
               round.HasComp<CartridgeAmmoComponent>(factory) &&
               _prototypes.TryIndex<EntityPrototype>(parent, out var holder) &&
               (holder.HasComp<GunComponent>(factory) || holder.HasComp<BallisticAmmoProviderComponent>(factory));
    }

    private bool IsLoadedRound(EntityUid item, EntityUid parent)
    {
        return HasComp<CartridgeAmmoComponent>(item) &&
               (HasComp<GunComponent>(parent) || HasComp<BallisticAmmoProviderComponent>(parent));
    }

    /// <summary><see cref="CMULoadoutItem.Flatten"/>, less loaded rounds.</summary>
    private IEnumerable<CMULoadoutItem> FlattenGear(CMULoadoutItem item)
    {
        yield return item;
        foreach (var child in item.Contents ?? new List<CMULoadoutItem>())
        {
            if (IsLoadedRound(child.Proto, item.Proto))
                continue;

            foreach (var inner in FlattenGear(child))
            {
                yield return inner;
            }
        }
    }

    #endregion

    #region Build

    /// <summary>
    ///     Whether kits are spawned rather than bought: at a vendor set up that way, and for admin ghosts, who
    ///     have no job or points and shouldn't use up the platoon's stock.
    /// </summary>
    public bool IsFree(EntityUid user, CMULoadoutVendorComponent vendor)
    {
        return vendor.Economy == CMULoadoutEconomy.Free || _access.IsAdminGhost(user);
    }

    /// <summary>
    ///     Buys and builds <paramref name="loadout"/> and packs it into a case at <paramref name="user"/>'s
    ///     feet. They take it out and put it on themselves.
    /// </summary>
    /// <param name="replacements">The user's <see cref="CMUSavedLoadoutList.Replacements"/>.</param>
    /// <param name="topUp">Leave out what they already carry.</param>
    public CMULoadoutBuildResult Print(EntityUid user, EntityUid loadoutVendor, CMUSavedLoadout loadout, CMULoadoutVendorComponent vendor,
        Dictionary<string, List<string>>? replacements = null, bool topUp = false)
    {
        var seller = new Seller
        {
            User = user,
            Free = IsFree(user, vendor),
            Drop = Transform(user).Coordinates,
            Replacements = replacements,
        };

        if (!seller.Free)
            CollectCandidates(seller, loadoutVendor, vendor);

        var carried = topUp ? CountCarried(user, loadout) : null;
        loadout = ChooseWeapons(seller, loadout, carried);
        seller.Patches.UnionWith(loadout.Flatten().Select(i => i.Proto));
        var wanted = carried != null ? FindMissing(seller, loadout, carried) : Worn(loadout);
        if (wanted.Count == 0)
        {
            seller.Result.Complete = true;
            return seller.Result;
        }

        // A top-up is for what was lost, not for what never fit.
        if (!topUp)
            seller.Result.Unavailable.AddRange(seller.Unfit.Keys.SelectMany(FlattenGear).Select(i => i.Proto));

        var obtained = new SortedDictionary<int, EntityUid>();
        foreach (var index in BuyOrder(seller, wanted))
        {
            var (slot, recorded) = wanted[index];
            if (Obtain(seller, recorded, null, null, 0, slot) is { } item)
                obtained[index] = item;
        }

        seller.Packed.AddRange(obtained.Values);

        // What a bundle gave that wasn't used is packed too.
        foreach (var (proto, count) in seller.Credits)
        {
            for (var i = 0; i < count; i++)
            {
                var spare = SpawnAtPosition(proto, seller.Drop);
                RaiseVended(seller, spare, seller.CreditVendors[proto]);
                seller.Spares.Add(spare);
            }
        }

        foreach (var pooled in seller.Pool)
        {
            QueueDel(pooled.Entity);
        }

        seller.Packed.AddRange(seller.Spares);
        seller.Result.Kit = PackCase(seller.Drop, loadout.Name, Name(user), seller.Packed);
        return seller.Result;
    }

    /// <summary>
    ///     The places of what is wanted, in the order it is bought: what the vendors stock as saved first, so a closest match
    ///     for something else never spends the choice or points an exact item needs.
    /// </summary>
    private static IEnumerable<int> BuyOrder(Seller seller, List<(string? Slot, CMULoadoutItem Item)> wanted)
    {
        return Enumerable.Range(0, wanted.Count)
            .OrderBy(i => seller.Free || seller.Sold.ContainsKey(wanted[i].Item.Proto) ? 0 : 1);
    }

    private static List<(string? Slot, CMULoadoutItem Item)> Worn(CMUSavedLoadout loadout)
    {
        return CMULoadoutSlots.EquipOrder
            .Where(loadout.Slots.ContainsKey)
            .Select(slot => ((string?) slot, loadout.Slots[slot]))
            .ToList();
    }

    /// <summary>
    ///     How many of a loadout's items the linked gear vendors could supply this user right now, by the
    ///     same rules and order as <see cref="Print"/> but buying nothing: points, stock, choices and limits
    ///     are set aside as it goes. Items a container comes with count as supplied with it, and
    ///     closest matches as supplied. Null for a free vendor, which supplies everything.
    /// </summary>
    public CMULoadoutStock? Estimate(EntityUid user, EntityUid loadoutVendor, CMUSavedLoadout loadout, CMULoadoutVendorComponent vendor,
        Dictionary<string, List<string>>? replacements = null)
    {
        if (IsFree(user, vendor))
            return null;

        var ledger = new CMULoadoutLedger();
        var seller = new Seller { User = user, Replacements = replacements, Ledger = ledger };
        CollectCandidates(seller, loadoutVendor, vendor);
        var origins = new Dictionary<CMULoadoutItem, CMULoadoutItem>();
        var built = ChooseWeapons(seller, loadout, null, origins);
        seller.Patches.UnionWith(built.Flatten().Select(i => i.Proto));
        var swaps = new Dictionary<string, CMULoadoutSwap>();
        var shortages = new Dictionary<CMULoadoutItem, CMULoadoutShortage>();
        var wanted = Worn(built);
        foreach (var index in BuyOrder(seller, wanted))
        {
            EstimateItem(seller, wanted[index].Item, null, true, wanted[index].Slot, swaps, shortages);
        }

        foreach (var (item, saved) in origins)
        {
            if (shortages.Remove(item, out var shortage))
                shortages[saved] = shortage;

            if (item.Proto != saved.Proto)
                swaps[saved.Proto] = new CMULoadoutSwap(item.Proto, new List<string> { item.Proto });
        }

        foreach (var (item, reason) in seller.Unfit)
        {
            foreach (var part in FlattenGear(item))
            {
                shortages[part] = reason;
            }
        }

        // Last, as these list what else each gun could be.
        foreach (var proto in loadout.Flatten().Select(i => i.Proto).Distinct())
        {
            if (FindWeapons(seller, proto) is { Count: > 0 } weapons &&
                DescribeSwap(seller, proto, weapons, swaps.GetValueOrDefault(proto)?.Issued) is { } swap)
            {
                swaps[proto] = swap;
            }
        }

        // Nothing to choose while the gun comes with it.
        foreach (var (proto, options) in seller.Parts)
        {
            var issued = swaps.GetValueOrDefault(proto)?.Issued;
            if ((issued != null || shortages.Keys.Any(i => i.Proto == proto)) &&
                DescribeSwap(seller, proto, options, issued) is { } swap)
            {
                swaps[proto] = swap;
            }
        }

        var missing = new Dictionary<int, CMULoadoutShortage>();
        var total = 0;
        foreach (var item in loadout.Flatten())
        {
            if (shortages.TryGetValue(item, out var shortage))
                missing[total] = shortage;

            total++;
        }

        return new CMULoadoutStock(total - missing.Count, total, swaps, missing, DescribeCosts(user, ledger));
    }

    private List<CMULoadoutCost> DescribeCosts(EntityUid user, CMULoadoutLedger ledger)
    {
        var costs = new List<CMULoadoutCost>();
        foreach (var (type, cost) in ledger.Points.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            var kind = type.Length == 0 ? null : type;
            if (cost > 0)
                costs.Add(new CMULoadoutCost(kind, cost, _vendors.CMUGetPoints(user, kind)));
        }

        return costs;
    }

    /// <returns>What would be issued; null when nothing would.</returns>
    private string? EstimateItem(Seller seller, CMULoadoutItem recorded, Dictionary<string, int>? comesWith,
        bool parentSupplied, string? slot, Dictionary<string, CMULoadoutSwap> swaps, Dictionary<CMULoadoutItem, CMULoadoutShortage> shortages)
    {
        var supplied = false;
        var shortage = CMULoadoutShortage.Container;
        var proto = recorded.Proto;
        if (parentSupplied && (!_prototypes.TryIndex<EntityPrototype>(recorded.Proto, out var prototype) || prototype.Abstract))
        {
            shortage = CMULoadoutShortage.Gone;
        }
        else if (parentSupplied && Has<RankChangerComponent>(recorded.Proto) && OwnChevron(seller) is { } chevron)
        {
            supplied = true;
            if (chevron != proto)
                swaps[proto] = new CMULoadoutSwap(chevron, new List<string> { chevron });
        }
        else if (parentSupplied)
        {
            if (comesWith != null && comesWith.GetValueOrDefault(recorded.Proto) > 0)
            {
                comesWith[recorded.Proto]--;
                supplied = true;
            }
            else
            {
                supplied = Buy(seller, recorded.Proto, out _, out shortage);
                if (!supplied && FindMatches(seller, recorded.Proto, slot) is { Count: > 0 } matches)
                {
                    var match = IssueOrder(seller, recorded.Proto, matches).FirstOrDefault(m => Buy(seller, m, out _, out _));
                    if (match != null)
                    {
                        supplied = true;
                        proto = match;
                    }

                    if (DescribeSwap(seller, recorded.Proto, matches, match) is { } swap)
                        swaps[recorded.Proto] = swap;
                }
                else if (!supplied && StockedPatches(seller, recorded.Proto).FirstOrDefault(p => Buy(seller, p, out _, out _)) is { } patch)
                {
                    supplied = true;
                    seller.Patches.Add(patch);
                    swaps[recorded.Proto] = new CMULoadoutSwap(patch, new List<string> { patch });
                }
            }
        }

        if (!supplied)
            shortages[recorded] = shortage;

        if (recorded.Contents is not { Count: > 0 } contents)
            return supplied ? proto : null;

        // Print never builds what goes inside an item it couldn't get.
        var inside = supplied ? new Dictionary<string, int>(DefaultContents(proto)) : null;
        var ownPatches = supplied && proto != recorded.Proto ? StartingPatches(proto) : new List<string>();
        var patched = 0;
        foreach (var child in contents.OrderBy(c => Has<WebbingComponent>(c.Proto) ? 0 : 1))
        {
            if (IsLoadedRound(child.Proto, recorded.Proto))
                continue;

            // Another uniform keeps the patches it comes with.
            if (ownPatches.Count > 0 && IsPatch(child.Proto))
            {
                if (patched < ownPatches.Count && ownPatches[patched] != child.Proto)
                    swaps[child.Proto] = new CMULoadoutSwap(ownPatches[patched], new List<string> { ownPatches[patched] });

                patched++;
                continue;
            }

            // What webbing comes with moves into the uniform it is attached to. Loose webbing keeps its own.
            if (EstimateItem(seller, child, inside, supplied, null, swaps, shortages) is { } issued &&
                inside != null && child.Contents is not { Count: > 0 } && Has<WebbingComponent>(issued))
            {
                foreach (var (id, count) in DefaultContents(issued))
                {
                    inside[id] = inside.GetValueOrDefault(id) + count;
                }
            }
        }

        return supplied ? proto : null;
    }

    /// <summary>
    ///     What an item always spawns holding: its storage fill, container fill, item slots' starting items, accessories and
    ///     visors. Shared between callers, so not to be changed.
    /// </summary>
    private IReadOnlyDictionary<string, int> DefaultContents(string proto)
    {
        if (_contents.TryGetValue(proto, out var known))
            return known;

        var contents = CreateDefaultContents(proto);
        // Clients name items too, so only real ones are remembered.
        if (_prototypes.HasIndex<EntityPrototype>(proto))
            _contents[proto] = contents;

        return contents;
    }

    private Dictionary<string, int> CreateDefaultContents(string proto)
    {
        var contents = new Dictionary<string, int>();
        if (!_prototypes.TryIndex<EntityPrototype>(proto, out var prototype))
            return contents;

        var factory = EntityManager.ComponentFactory;
        if (prototype.TryComp(out StorageFillComponent? storageFill, factory))
        {
            foreach (var entry in storageFill.Contents)
            {
                // Some only come now and then, and only one of a group does. Nobody knows which.
                if (entry.PrototypeId is { } id && entry.SpawnProbability >= 1f && (entry.GroupId == null || storageFill.Contents.Count(e => e.GroupId == entry.GroupId) == 1))
                    Add(id, Math.Max(1, entry.Amount));
            }
        }

        if (prototype.TryComp(out ContainerFillComponent? containerFill, factory))
        {
            foreach (var id in containerFill.Containers.Values.SelectMany(c => c))
            {
                Add(id);
            }
        }

        if (prototype.TryComp(out ItemSlotsComponent? itemSlots, factory))
        {
            foreach (var slot in itemSlots.Slots.Values)
            {
                if (slot.StartingItem is { } id)
                    Add(id);
            }
        }

        if (prototype.TryComp(out CMItemSlotsComponent? slots, factory) && slots is { Slot: not null, Count: { } slotCount })
        {
            if (slots.StartingItem is { } repeated)
            {
                Add(repeated, slotCount);
            }
            else if (slots.StartingItems is { } starting)
            {
                foreach (var id in starting)
                {
                    if (slotCount-- > 0)
                        Add(id);
                }
            }
        }

        foreach (var id in StartingAttachments(proto).Values)
        {
            Add(id);
        }

        if (prototype.TryComp(out UniformAccessoryHolderComponent? holder, factory) && holder.StartingAccessories is { } accessories)
        {
            foreach (var id in accessories)
            {
                Add(id);
            }
        }

        if (prototype.TryComp(out IntegratedVisorsComponent? visors, factory))
        {
            foreach (var id in visors.VisorsToAdd)
            {
                Add(id);
            }
        }

        return contents;

        void Add(string id, int amount = 1)
        {
            contents[id] = contents.GetValueOrDefault(id) + amount;
        }
    }

    /// <summary>The gear vendors a loadout vendor can buy from for this user, with their distance to it.</summary>
    private void GetLinkedVendors(EntityUid user, EntityUid loadoutVendor, CMULoadoutVendorComponent vendor,
        List<(Entity<CMAutomatedVendorComponent> Vendor, float Distance)> linked)
    {
        var vendorXform = Transform(loadoutVendor);
        var vendorPos = _transform.GetWorldPosition(vendorXform);
        var query = EntityQueryEnumerator<CMAutomatedVendorComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var comp, out var xform))
        {
            if (xform.MapID != vendorXform.MapID)
                continue;

            if (vendorXform.GridUid is { } grid && xform.GridUid != grid)
                continue;

            var distance = (_transform.GetWorldPosition(xform) - vendorPos).Length();
            if (vendor.LinkRange is { } range && distance > range)
                continue;

            var ent = new Entity<CMAutomatedVendorComponent>(uid, comp);
            if (_vendors.CMUCanLoadoutBuyFrom(ent, user))
                linked.Add((ent, distance));
        }
    }

    /// <summary>How many gear vendors this user's loadouts would be bought from; the terminal shows it.</summary>
    public int CountLinkedVendors(EntityUid user, EntityUid loadoutVendor, CMULoadoutVendorComponent vendor)
    {
        var linked = new List<(Entity<CMAutomatedVendorComponent>, float)>();
        GetLinkedVendors(user, loadoutVendor, vendor, linked);
        return linked.Count;
    }

    private void CollectCandidates(Seller seller, EntityUid loadoutVendor, CMULoadoutVendorComponent vendor)
    {
        var grants = new List<EntProtoId>();
        var linked = new List<(Entity<CMAutomatedVendorComponent> Vendor, float Distance)>();
        GetLinkedVendors(seller.User, loadoutVendor, vendor, linked);
        foreach (var (ent, distance) in linked)
        {
            var comp = ent.Comp;
            for (var s = 0; s < comp.Sections.Count; s++)
            {
                var section = comp.Sections[s];
                for (var e = 0; e < section.Entries.Count; e++)
                {
                    var entry = section.Entries[e];
                    grants.Clear();
                    _vendors.CMUGetLoadoutGrants(ent, seller.User, section, entry, grants);
                    if (grants.Count == 0)
                        continue;

                    // Buy from free stock first, then the clothing choices, then points.
                    var priority = 0;
                    if ((entry.Choices ?? section.Choices) != null ||
                        section.TakeOne != null ||
                        section.TakeAll != null ||
                        entry.MaxPerUser != null)
                    {
                        priority += 10;
                    }

                    if (entry.Points is { } points)
                        priority += 20 + points;

                    // A bundle hands out more than was asked for, so it is the last resort.
                    if (grants.Count > 1)
                        priority += 1000;

                    // What a closest match gives up in likeness: a little for points, a lot for a whole bundle.
                    var cost = (entry.Points ?? 0) * 0.002f + (grants.Count > 1 ? 0.5f : 0f);
                    foreach (var grant in grants)
                    {
                        if (!seller.Sold.TryGetValue(grant, out var cheapest) || cost < cheapest)
                            seller.Sold[grant] = cost;
                    }

                    seller.Candidates.Add(new Candidate(ent, s, e, grants.Select(g => g.Id).ToList(), priority, distance));
                }
            }
        }

        seller.Candidates.Sort((a, b) =>
        {
            var byPriority = a.Priority.CompareTo(b.Priority);
            return byPriority != 0 ? byPriority : a.Distance.CompareTo(b.Distance);
        });

        foreach (var candidate in seller.Candidates)
        {
            foreach (var grant in candidate.Grants.Distinct())
            {
                seller.Sellers.GetOrNew(grant).Add(candidate);
            }
        }
    }

    /// <summary>
    ///     Gets an item for a recorded slot: a free leftover first, else bought and spawned, else the closest
    ///     match for gear nobody here stocks. Then fills it.
    /// </summary>
    private EntityUid? Obtain(Seller seller, CMULoadoutItem recorded, EntityUid? owner, string? container, int depth, string? slot = null)
    {
        if (!_prototypes.TryIndex<EntityPrototype>(recorded.Proto, out var prototype) || prototype.Abstract)
        {
            seller.Result.Invalid.Add(recorded.Proto);
            return null;
        }

        if (Has<RankChangerComponent>(recorded.Proto) && OwnChevron(seller) is { } chevron)
            return IssueChevron(seller, chevron);

        EntityUid item;
        if (TakeFromPool(seller, recorded.Proto, owner, container) is { } pooled)
        {
            item = pooled;
        }
        else
        {
            var proto = recorded.Proto;
            if (!Buy(seller, proto, out var source, out _))
            {
                var match = IssueOrder(seller, proto, FindMatches(seller, proto, slot))
                    .Concat(StockedPatches(seller, proto))
                    .FirstOrDefault(m => Buy(seller, m, out source, out _));
                if (match == null)
                {
                    // What was packed inside it can't come either.
                    seller.Result.Unavailable.AddRange(FlattenGear(recorded).Select(i => i.Proto));
                    return null;
                }

                seller.Patches.Add(match);
                seller.Result.Swapped.Add((proto, match));
                proto = match;
            }
            else if (seller.StandsFor.TryGetValue(proto, out var saved))
            {
                seller.Result.Swapped.Add((saved, proto));
            }

            item = SpawnAtPosition(proto, seller.Drop);
            seller.Result.Bought++;
            RaiseVended(seller, item, source);
        }

        ApplyCount(seller, item, recorded);
        Fill(seller, item, recorded, depth);
        return item;
    }

    /// <summary>Pays for an item, a bundle's spare first and then the first vendor entry that sells it, or sets it aside for an estimate.</summary>
    /// <param name="source">The vendor it came from.</param>
    /// <param name="shortage">Why not, when nothing would sell it.</param>
    private bool Buy(Seller seller, string proto, out EntityUid? source, out CMULoadoutShortage shortage)
    {
        source = null;
        shortage = CMULoadoutShortage.None;
        if (seller.Free)
            return true;

        if (seller.Credits.TryGetValue(proto, out var credit) && credit > 0)
        {
            seller.Credits[proto] = credit - 1;
            source = seller.CreditVendors[proto];
            return true;
        }

        foreach (var candidate in seller.SellersOf(proto))
        {
            var refusal = _vendors.CMUTryLoadoutBuy(candidate.Vendor, seller.User, candidate.Section, candidate.Entry, seller.Ledger);
            if (refusal != CMULoadoutShortage.None)
            {
                if (refusal > shortage)
                    shortage = refusal;

                continue;
            }

            var vendor = candidate.Vendor.Comp;
            seller.Result.Purchases.Add(vendor.Sections[candidate.Section].Entries[candidate.Entry].Id);
            foreach (var grant in candidate.Grants)
            {
                seller.Credits[grant] = seller.Credits.GetValueOrDefault(grant) + 1;
                seller.CreditVendors[grant] = candidate.Vendor;
            }

            seller.Credits[proto]--;
            source = candidate.Vendor;
            shortage = CMULoadoutShortage.None;
            return true;
        }

        if (shortage == CMULoadoutShortage.None)
            shortage = CMULoadoutShortage.NotStocked;

        return false;
    }

    private void RaiseVended(Seller seller, EntityUid item, EntityUid? source)
    {
        var userEv = new RMCAutomatedVendedUserEvent(item);
        RaiseLocalEvent(seller.User, ref userEv);

        if (source is not { } vendor)
            return;

        var vendorEv = new CMUVendorVendedItemEvent(seller.User, item);
        RaiseLocalEvent(vendor, ref vendorEv);
    }

    private void ApplyCount(Seller seller, EntityUid item, CMULoadoutItem recorded)
    {
        if (recorded.Count is not { } count || !TryComp(item, out StackComponent? stack))
            return;

        // Bought stacks come at the vendor's size: a smaller saved stack is trimmed, a bigger one isn't grown.
        var target = seller.Free ? count : Math.Min(count, stack.Count);
        if (target > 0 && target != stack.Count)
            _stack.SetCount((item, stack), target);
    }

    /// <summary>Makes <paramref name="item"/>'s containers hold what was recorded, keeping matching free contents.</summary>
    private void Fill(Seller seller, EntityUid item, CMULoadoutItem recorded, int depth)
    {
        // It comes with what it should hold.
        if (recorded.Filled == true)
            return;

        var wanted = new Dictionary<string, List<CMULoadoutItem>>();
        var ownPatches = KeepOwnPatches(seller, item, recorded);
        if (depth < CMULoadoutSlots.MaxDepth && recorded.Contents != null)
        {
            foreach (var child in recorded.Contents)
            {
                if (child.Container is not { } containerId || IsIgnoredContainer(item, containerId) ||
                    IsLoadedRound(child.Proto, recorded.Proto) || ownPatches && IsPatch(child.Proto))
                    continue;

                if (!wanted.TryGetValue(containerId, out var list))
                {
                    list = new List<CMULoadoutItem>();
                    wanted[containerId] = list;
                }

                list.Add(child);
            }
        }

        // Free contents of containers the loadout doesn't use go back in the pool first, so they can be reused.
        if (TryComp(item, out ContainerManagerComponent? manager))
        {
            foreach (var (id, container) in manager.Containers.ToArray())
            {
                if (wanted.ContainsKey(id) || IsIgnoredContainer(item, id))
                    continue;

                PoolContents(seller, item, container);
            }
        }

        // Webbing first: attaching it gives the uniform the storage the rest goes into.
        var order = wanted.Keys.ToList();
        if (TryComp(item, out WebbingClothingComponent? webbing) && order.Remove(webbing.Container))
            order.Insert(0, webbing.Container);

        foreach (var containerId in order)
        {
            FillContainer(seller, item, containerId, wanted[containerId], depth);
        }
    }

    private void FillContainer(Seller seller, EntityUid owner, string containerId, List<CMULoadoutItem> wanted, int depth)
    {
        var missing = new List<CMULoadoutItem>();
        if (_container.TryGetContainer(owner, containerId, out var container))
        {
            var free = container.ContainedEntities.Where(e => HasComp<ItemComponent>(e) && !IsLoadedRound(e, owner)).ToList();
            var claimed = new HashSet<EntityUid>();
            foreach (var want in wanted)
            {
                var match = free.FirstOrDefault(e => !claimed.Contains(e) && MetaData(e).EntityPrototype?.ID == want.Proto);
                if (match == default)
                {
                    missing.Add(want);
                    continue;
                }

                claimed.Add(match);
                ApplyCount(seller, match, want);
                Fill(seller, match, want, depth + 1);
            }

            foreach (var leftover in free)
            {
                if (!claimed.Contains(leftover))
                    Pool(seller, owner, container, leftover);
            }
        }
        else
        {
            missing.AddRange(wanted);
        }

        foreach (var want in missing)
        {
            if (Obtain(seller, want, owner, containerId, depth + 1) is not { } item)
                continue;

            // What no longer fits where it was saved is packed loose in the case.
            if (!Place(seller, owner, containerId, item, want))
                seller.Spares.Add(item);
        }
    }

    private bool Place(Seller seller, EntityUid owner, string containerId, EntityUid item, CMULoadoutItem recorded)
    {
        if (TryComp(owner, out WebbingClothingComponent? webbing) && webbing.Container == containerId)
            return _webbing.Attach((owner, webbing), item, null, out _);

        if (TryComp(owner, out AttachableHolderComponent? holder) && _attachableHolder.HasSlot((owner, holder), containerId))
            return _attachableHolder.Attach((owner, holder), item, seller.User, containerId);

        if (TryComp(owner, out StorageComponent? storage) && storage.Container?.ID == containerId)
        {
            if (recorded is { X: { } x, Y: { } y })
            {
                var direction = (Direction) (recorded.Dir ?? 0);
                var location = new ItemStorageLocation(direction.ToAngle(), new Vector2i(x, y));
                if (_storage.InsertAt((owner, storage), item, location, out _, playSound: false, stackAutomatically: false))
                    return true;
            }

            return _storage.Insert(owner, item, out _, storageComp: storage, playSound: false, stackAutomatically: false);
        }

        if (TryComp(owner, out ItemSlotsComponent? itemSlots) && _itemSlots.TryGetSlot((owner, itemSlots), containerId, out var slot))
            return _itemSlots.TryInsert(owner, slot, item, null, excludeUserAudio: true);

        return _container.TryGetContainer(owner, containerId, out var container) && _container.Insert(item, container);
    }

    private void PoolContents(Seller seller, EntityUid owner, BaseContainer container)
    {
        foreach (var contained in container.ContainedEntities.ToArray())
        {
            if (HasComp<ItemComponent>(contained) && !IsLoadedRound(contained, owner))
                Pool(seller, owner, container, contained);
        }
    }

    private void Pool(Seller seller, EntityUid owner, BaseContainer container, EntityUid item)
    {
        if (seller.Kept.Contains(item) ||
            MetaData(item).EntityPrototype is not { } prototype ||
            !_container.Remove(item, container, force: true, destination: seller.Drop))
        {
            return;
        }

        seller.Pool.Add(new Pooled(item, prototype.ID, owner, container.ID));
    }

    /// <summary>A free leftover of this prototype, preferring one that came out of the same container.</summary>
    private EntityUid? TakeFromPool(Seller seller, string proto, EntityUid? owner, string? container)
    {
        var best = -1;
        for (var i = 0; i < seller.Pool.Count; i++)
        {
            var pooled = seller.Pool[i];
            if (pooled.Proto != proto || TerminatingOrDeleted(pooled.Entity))
                continue;

            if (pooled.Owner == owner && pooled.Container == container)
            {
                best = i;
                break;
            }

            if (best < 0)
                best = i;
        }

        if (best < 0)
            return null;

        var entity = seller.Pool[best].Entity;
        seller.Pool.RemoveAt(best);
        return entity;
    }

    #endregion

    #region Topping up

    /// <summary>
    ///     What <paramref name="loadout"/> still needs. Something missing from a bag they still have is listed
    ///     on its own, to be packed loose; a missing bag is listed with whatever of its contents is missing too.
    ///     <paramref name="carried"/>, from <see cref="CountCarried"/>, is used up as it goes.
    ///     A closest match they already have counts as the item it stands in for.
    /// </summary>
    private List<(string? Slot, CMULoadoutItem Item)> FindMissing(Seller seller, CMUSavedLoadout loadout, Dictionary<string, int> carried)
    {
        var worn = Worn(loadout);

        // What is there exactly is accounted for first, so nothing is taken for a stand-in that is wanted as itself.
        var needed = new Dictionary<CMULoadoutItem, int>();
        foreach (var item in worn.SelectMany(w => FlattenGear(w.Item)))
        {
            var want = Math.Max(1, item.Count ?? 1);
            var used = Math.Min(want, carried.GetValueOrDefault(item.Proto));
            if (used > 0)
                carried[item.Proto] -= used;

            if (used < want)
                needed[item] = want - used;
        }

        foreach (var (slot, item) in worn)
        {
            if (!needed.ContainsKey(item))
                continue;

            var standIn = IssueOrder(seller, item.Proto, FindMatches(seller, item.Proto, slot))
                .FirstOrDefault(m => carried.GetValueOrDefault(m) > 0);
            if (standIn == null)
                continue;

            carried[standIn]--;
            needed.Remove(item);
        }

        // A chevron or patch they wear counts for a saved one, which would only be printed as theirs anyway.
        foreach (var item in needed.Keys.ToList())
        {
            if (AlikeAccessory(item.Proto) is not { } alike)
                continue;

            carried[alike]--;
            needed.Remove(item);
        }

        var missing = new List<(string? Slot, CMULoadoutItem Item)>();
        foreach (var (slot, item) in worn)
        {
            Collect(item, slot, null);
        }

        return missing;

        string? AlikeAccessory(string wanted)
        {
            var chevron = Has<RankChangerComponent>(wanted);
            if (!chevron && (seller.Sold.ContainsKey(wanted) || !IsPatch(wanted)))
                return null;

            return carried.Where(c => c.Value > 0 && (chevron ? Has<RankChangerComponent>(c.Key) : IsPatch(c.Key))).Select(c => c.Key).FirstOrDefault();
        }

        void Collect(CMULoadoutItem item, string? slot, CMULoadoutItem? parent)
        {
            CMULoadoutItem? copy = null;
            if (needed.TryGetValue(item, out var count))
            {
                copy = new CMULoadoutItem
                {
                    Proto = item.Proto,
                    Container = item.Container,
                    Count = item.Count == null ? null : count,
                    X = item.X,
                    Y = item.Y,
                    Dir = item.Dir,
                    Filled = item.Filled,
                };

                if (parent == null)
                    missing.Add((slot, copy));
                else
                    (parent.Contents ??= new List<CMULoadoutItem>()).Add(copy);
            }

            foreach (var child in item.Contents ?? new List<CMULoadoutItem>())
            {
                Collect(child, null, copy);
            }
        }
    }

    /// <summary>
    ///     How many of each item the user wears, holds, or has inside either. Stacks count by their size, and an emptied
    ///     pill bottle or packet, flare pouch or flare pack only when <paramref name="loadout"/> has one like that.
    /// </summary>
    private Dictionary<string, int> CountCarried(EntityUid user, CMUSavedLoadout loadout)
    {
        var items = new List<CMULoadoutItem>(Capture(user).Values);
        var budget = CMULoadoutSlots.MaxItems;
        foreach (var held in _hands.EnumerateHeld(user))
        {
            if (CaptureItem(held, null, 0, ref budget) is { } item)
                items.Add(item);
        }

        var carried = new Dictionary<string, int>();
        var saved = loadout.Flatten().ToList();
        items.ForEach(Count);
        return carried;

        void Count(CMULoadoutItem item)
        {
            if (IsEmptied(item) && !saved.Exists(i => i.Proto == item.Proto && IsEmptied(i)))
                return;

            Add(item.Proto, Math.Max(1, item.Count ?? 1));

            // The loadout has one as a single item, so what is in it doesn't stand for anything saved loose.
            if (saved.Exists(i => i.Proto == item.Proto && i.Filled == true))
                return;

            // Loadouts saved before full ones were a single item list what is in them.
            if (item.Filled == true)
            {
                foreach (var (proto, count) in DefaultContents(item.Proto))
                {
                    Add(proto, count);
                }
            }

            item.Contents?.ForEach(Count);
        }

        void Add(string proto, int count)
        {
            carried[proto] = carried.GetValueOrDefault(proto) + count;
        }

        bool IsEmptied(CMULoadoutItem item)
        {
            return item.Filled != true && item.Contents == null && ComesFilled(item.Proto);
        }
    }

    #endregion

    #region Packing

    /// <summary>
    ///     Spawns a case at <paramref name="coordinates"/> holding <paramref name="items"/>, labelled with whose it is.
    ///     Null, and no case, when there is nothing to pack.
    /// </summary>
    public EntityUid? PackCase(EntityCoordinates coordinates, string name, string owner, List<EntityUid> items)
    {
        if (items.Count == 0)
            return null;

        var uid = SpawnAtPosition(KitPrototype, coordinates);
        _metaData.SetEntityName(uid, Loc.GetString("cmu-loadout-kit-name", ("name", name), ("owner", owner)));

        // As big as this kit needs, so nothing is left out for lack of room.
        var cell = Comp<FixedItemSizeStorageComponent>(uid).Size;
        var rows = (items.Count + Columns - 1) / Columns;
        _storage.CMUSetGrid(uid, new Box2i(0, 0, Columns * cell.X - 1, rows * cell.Y - 1));

        // Anything that can't go in stays on the floor beside the case.
        var storage = Comp<StorageComponent>(uid);
        foreach (var item in items)
        {
            _storage.Insert(uid, item, out _, storageComp: storage, playSound: false, stackAutomatically: false);
        }

        if (storage.Container.ContainedEntities.Count > 0)
            return uid;

        Del(uid);
        return null;
    }

    /// <summary>Spawns a paper listing the items of a loadout that couldn't be printed.</summary>
    public EntityUid WriteShortages(EntityCoordinates coordinates, string name, string owner, IEnumerable<string> missing)
    {
        var text = new StringBuilder(Loc.GetString("cmu-loadout-shortage-list-header",
            ("name", FormattedMessage.EscapeText(name)), ("owner", FormattedMessage.EscapeText(owner))));
        foreach (var group in missing.GroupBy(id => _prototypes.TryIndex<EntityPrototype>(id, out var proto) ? proto.Name : id))
        {
            text.Append('\n');
            text.Append(Loc.GetString("cmu-loadout-shortage-list-line", ("item", FormattedMessage.EscapeText(group.Key)), ("count", group.Count())));
        }

        var uid = SpawnAtPosition(ListPrototype, coordinates);
        _metaData.SetEntityName(uid, Loc.GetString("cmu-loadout-shortage-list-name", ("name", name)));
        _paper.SetContent(uid, text.ToString());
        return uid;
    }

    #endregion

    private sealed class Seller
    {
        public EntityUid User;
        public bool Free;
        public EntityCoordinates Drop;

        /// <summary>What an estimate has set aside. Null when the kit is really being bought.</summary>
        public CMULoadoutLedger? Ledger;
        public readonly List<Candidate> Candidates = new();

        /// <summary>The <see cref="Candidates"/> that hand out each item, in the same order.</summary>
        public readonly Dictionary<string, List<Candidate>> Sellers = new();

        public List<Candidate> SellersOf(string proto)
        {
            return Sellers.GetValueOrDefault(proto) ?? NoSellers;
        }

        /// <summary>Everything the linked vendors stock, with what choosing it as a closest match costs in likeness.</summary>
        public readonly Dictionary<string, float> Sold = new();

        /// <summary>The user's own choices, see <see cref="CMUSavedLoadoutList.Replacements"/>.</summary>
        public Dictionary<string, List<string>>? Replacements;
        public readonly Dictionary<string, int> Credits = new();
        public readonly Dictionary<string, EntityUid> CreditVendors = new();
        public readonly List<Pooled> Pool = new();

        /// <summary>What the guns the user chose, and the ammo for them, were in the saved kit.</summary>
        public readonly Dictionary<string, string> StandsFor = new();

        /// <summary>Attachments and ammo the user can't have as saved, and what fits in their place.</summary>
        public readonly Dictionary<string, List<Match>> Parts = new();

        /// <summary>Saved attachments left off the chosen gun, and why.</summary>
        public readonly Dictionary<CMULoadoutItem, CMULoadoutShortage> Unfit = new();

        /// <summary>The chevron the user is entitled to, once looked up.</summary>
        public string? Chevron;
        public bool ChevronKnown;

        /// <summary>What the kit asks for and has been given, so no patch stands in twice.</summary>
        public readonly HashSet<string> Patches = new();

        /// <summary>Free contents that stay where they are.</summary>
        public readonly HashSet<EntityUid> Kept = new();

        /// <summary>What goes in the case, in the order it is worn.</summary>
        public readonly List<EntityUid> Packed = new();

        /// <summary>Loose items: unused parts of a bundle, and what didn't fit where it was saved.</summary>
        public readonly List<EntityUid> Spares = new();

        public readonly CMULoadoutBuildResult Result = new();
    }

    private static readonly List<Candidate> NoSellers = new();

    private readonly record struct Candidate(
        Entity<CMAutomatedVendorComponent> Vendor,
        int Section,
        int Entry,
        List<string> Grants,
        int Priority,
        float Distance);

    private readonly record struct Pooled(EntityUid Entity, string Proto, EntityUid Owner, string Container);
}

public sealed class CMULoadoutBuildResult
{
    public int Bought;

    /// <summary>The vendor entries paid for, bundles as themselves. Empty for a free kit.</summary>
    public readonly List<string> Purchases = new();

    /// <summary>The case everything was packed in. Null when none of the loadout could be supplied.</summary>
    public EntityUid? Kit;

    /// <summary>A top-up of someone already carrying everything: nothing was printed.</summary>
    public bool Complete;

    /// <summary>Gear nobody here stocks, and the closest match issued for it.</summary>
    public readonly List<(string Wanted, string Issued)> Swapped = new();

    /// <summary>Prototypes no linked vendor could sell.</summary>
    public readonly List<string> Unavailable = new();

    /// <summary>Prototypes that no longer exist.</summary>
    public readonly List<string> Invalid = new();
}
