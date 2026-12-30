using System.Linq;
using System.Text.RegularExpressions;
using Content.Server.CMU14.Marines.Roles.Chevrons;
using Content.Shared._RMC14.Armor;
using Content.Shared._RMC14.Attachable.Components;
using Content.Shared._RMC14.Attachable.Systems;
using Content.Shared._RMC14.Item;
using Content.Shared._RMC14.UniformAccessories;
using Content.Shared._RMC14.Vendors;
using Content.Shared._RMC14.Webbing;
using Content.Shared.Clothing.Components;
using Content.Shared.CMU14.Attachable;
using Content.Shared.CMU14.Marines.Roles.Ranks;
using Content.Shared.CMU14.Vendors.Loadouts;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Inventory;
using Content.Shared.Radio.Components;
using Content.Shared.Storage;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Shared.Whitelist;
using Robust.Shared.Prototypes;

namespace Content.Server.CMU14.Vendors.Loadouts;

/// <summary>
///     What is issued in place of a saved item that isn't stocked, or isn't the user's to wear.
/// </summary>
/// <remarks>
///     Worn gear (uniforms, armor, headgear, boots, bags, belts, pouches and webbing) is swapped for the closest match
///     unasked. Guns, attachments and ammo only change by the player's choice, and loose items inside bags never do.
///     Something the vendors do stock but can't sell now (out of stock, no points left, not for this job) isn't swapped
///     either, so a swap never gets around a limit; the swap itself is bought by the same rules.
///     Chevrons and patches say who someone is now, not who they were when they saved the kit.
/// </remarks>
public sealed partial class CMULoadoutBuilderSystem
{
    [Dependency] private ChevronSystem _chevrons = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;

    /// <summary>Below this the nearest item isn't alike enough to stand in. Similarity runs from 0 to 1.</summary>
    private const float MinSimilarity = 0.25f;

    /// <summary>How many replacements the player is offered for one item.</summary>
    private const int MaxOptions = 40;

    private const string PatchCategory = "Patch";

    /// <summary>Words every item has, or that name a pattern rather than what the thing is.</summary>
    private static readonly HashSet<string> CommonWords = new()
    {
        "cm", "rmc", "cmu", "au", "clothing", "pattern", "the", "of", "a", "and", "with", "for", "base",
    };

    /// <summary>Slots where something that holds nothing is a weapon or tool being carried, not gear.</summary>
    private const SlotFlags CarryingSlots = SlotFlags.BACK | SlotFlags.BELT | SlotFlags.POCKET | SlotFlags.SUITSTORAGE;

    private readonly Dictionary<string, Dictionary<string, int>> _contents = new();
    private readonly Dictionary<string, HashSet<string>> _nameWords = new();
    private readonly Dictionary<string, GearProfile?> _profiles = new();
    private readonly Dictionary<string, WeaponProfile?> _weapons = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(_ =>
        {
            _contents.Clear();
            _nameWords.Clear();
            _profiles.Clear();
            _weapons.Clear();
        });
    }

    /// <summary>
    ///     What could stand in for <paramref name="wanted"/> from what the seller stocks, nearest first,
    ///     whether or not it is near enough to issue unasked. Empty when it is stocked as itself, or isn't gear.
    /// </summary>
    /// <param name="slot">The inventory slot it was worn in; null for something kept inside another item, of which only webbing is matched.</param>
    private List<Match> FindMatches(Seller seller, string wanted, string? slot)
    {
        if (seller.Free || seller.Sold.ContainsKey(wanted) || GetProfile(wanted) is not { } profile)
            return new List<Match>();

        // What is kept inside something has to be itself: a pill bottle's match would hold another medicine.
        // Webbing is the exception, being worn on the uniform.
        if (slot == null && !profile.Webbing)
            return new List<Match>();

        var flags = profile.Slots;
        if (slot != null && _inventory.TryGetSlot(seller.User, slot, out var definition))
            flags &= definition.SlotFlags;

        var matches = new List<Match>();
        foreach (var (proto, cost) in seller.Sold)
        {
            if (GetProfile(proto) is not { } other || !CanStandIn(profile, other, flags))
                continue;

            var similarity = Similarity(profile, other);
            matches.Add(new Match(proto, similarity - cost, similarity >= MinSimilarity));
        }

        return matches.OrderByDescending(m => m.Score).ThenBy(m => m.Proto, StringComparer.Ordinal).ToList();
    }

    /// <summary>The matches to try for <paramref name="wanted"/>, in order: the player's own choices, then the closest.</summary>
    private static IEnumerable<string> IssueOrder(Seller seller, string wanted, List<Match> matches)
    {
        var chosen = seller.Replacements?.GetValueOrDefault(wanted) ?? new List<string>();
        return chosen
            .Where(c => matches.Exists(m => m.Proto == c))
            .Concat(matches.Where(m => m.Close && !chosen.Contains(m.Proto)).Select(m => m.Proto));
    }

    /// <summary>What the player is offered in place of <paramref name="wanted"/>: matches a vendor would sell them now.</summary>
    private CMULoadoutSwap? DescribeSwap(Seller seller, string wanted, List<Match> matches, string? issued)
    {
        var options = matches
            .Where(m => m.Proto == issued || CanBuy(seller, m.Proto))
            .Select(m => m.Proto)
            .Take(MaxOptions)
            .ToList();
        if (issued != null && !options.Contains(issued))
            options.Add(issued);

        if (options.Count == 0)
            return null;

        var chosen = issued != null && seller.Replacements?.GetValueOrDefault(wanted)?.Contains(issued) == true;
        return new CMULoadoutSwap(issued, options, chosen);
    }

    private bool CanBuy(Seller seller, string proto)
    {
        return seller.SellersOf(proto).Exists(c =>
            _vendors.CMUTryLoadoutBuy(c.Vendor, seller.User, c.Section, c.Entry, new CMULoadoutLedger()) == CMULoadoutShortage.None);
    }

    /// <summary>
    ///     Records that the user wants <paramref name="issued"/> in place of <paramref name="wanted"/> from the
    ///     vendors linked here, or the closest match again when null. Choices made at vendors stocking other
    ///     gear are kept. False, changing nothing, if it isn't stocked here or can't stand in.
    /// </summary>
    public bool TrySetReplacement(EntityUid user, EntityUid loadoutVendor, CMULoadoutVendorComponent vendor,
        CMUSavedLoadoutList saved, string wanted, string? issued)
    {
        var seller = new Seller { User = user };
        CollectCandidates(seller, loadoutVendor, vendor);
        if (issued != null &&
            (!seller.Sold.ContainsKey(issued) || !CanReplacePart(seller, wanted, issued) &&
             (seller.Sold.ContainsKey(wanted) || !CanReplace(wanted, issued))))
        {
            return false;
        }

        var known = saved.Replacements?.GetValueOrDefault(wanted);
        if (known == null)
        {
            if (issued == null || saved.Replacements?.Count >= CMULoadoutSlots.MaxReplacedItems)
                return false;

            known = new List<string>();
            (saved.Replacements ??= new Dictionary<string, List<string>>())[wanted] = known;
        }

        known.RemoveAll(seller.Sold.ContainsKey);
        if (issued != null)
            known.Insert(0, issued);

        if (known.Count > CMULoadoutSlots.MaxReplacementsPerItem)
            known.RemoveRange(CMULoadoutSlots.MaxReplacementsPerItem, known.Count - CMULoadoutSlots.MaxReplacementsPerItem);

        if (known.Count == 0)
            saved.Replacements!.Remove(wanted);

        return true;
    }

    /// <summary>
    ///     Attachments and ammo can be stocked and still not fit the gun chosen. Whether the new one does is
    ///     checked as the kit is built, since a choice covers all of the user's loadouts.
    /// </summary>
    private bool CanReplacePart(Seller seller, string wanted, string issued)
    {
        return Has<AttachableComponent>(wanted) && Has<AttachableComponent>(issued) ||
               IsAmmo(wanted) && !IsEmpty(issued) && seller.Sold.Keys.Any(gun => Takes(gun, issued));
    }

    private bool CanReplace(string wanted, string issued)
    {
        if (GetWeapon(wanted) is { } weapon)
            return GetWeapon(issued) is { } gun && CanStandIn(weapon, gun);

        return GetProfile(wanted) is { } profile &&
               GetProfile(issued) is { } other &&
               CanStandIn(profile, other, profile.Slots);
    }

    /// <param name="Close">Alike enough to issue without the player choosing it.</param>
    private readonly record struct Match(string Proto, float Score, bool Close);

    private static bool CanStandIn(GearProfile wanted, GearProfile other, SlotFlags flags)
    {
        if (wanted.Webbing || other.Webbing)
            return wanted.Webbing && other.Webbing;

        // A grenade belt is no use to someone who wanted a tool belt.
        if (wanted.Holds.Count > 0 && other.Holds.Count > 0 && !wanted.Holds.Overlaps(other.Holds))
            return false;

        return (other.Slots & flags) != 0 && wanted.Cells > 0 == other.Cells > 0;
    }

    /// <summary>How alike two pieces of gear are, from 0 to 1: what they hold, protect, do and are called.</summary>
    private static float Similarity(GearProfile a, GearProfile b)
    {
        var score = 3f * Overlap(a.Words, b.Words) + 2f * Overlap(a.Components, b.Components) + Overlap(a.Parents, b.Parents);
        var weight = 6f;

        if (a.Cells > 0)
        {
            score += 2f * Math.Min(a.Cells, b.Cells) / Math.Max(a.Cells, b.Cells) + 3f * Overlap(a.Holds, b.Holds);
            weight += 5f;
        }

        if (a.Armor.Any(v => v != 0) || b.Armor.Any(v => v != 0))
        {
            var difference = 0f;
            var total = 0f;
            for (var i = 0; i < a.Armor.Length; i++)
            {
                difference += Math.Abs(a.Armor[i] - b.Armor[i]);
                total += Math.Max(Math.Abs(a.Armor[i]), Math.Abs(b.Armor[i]));
            }

            score += 3f * (1f - Math.Min(1f, difference / total));
            weight += 3f;
        }

        return score / weight;
    }

    private static float Overlap(HashSet<string> a, HashSet<string> b)
    {
        if (a.Count == 0 && b.Count == 0)
            return 1f;

        var shared = a.Count(b.Contains);
        return (float) shared / (a.Count + b.Count - shared);
    }

    /// <summary>What a prototype is as gear; null for anything that isn't worn, and for weapons.</summary>
    private GearProfile? GetProfile(string id)
    {
        if (_profiles.TryGetValue(id, out var known))
            return known;

        // Clients name items too, so only real ones are remembered.
        if (!_prototypes.HasIndex<EntityPrototype>(id))
            return null;

        return _profiles[id] = CreateProfile(id);
    }

    private GearProfile? CreateProfile(string id)
    {
        if (!_prototypes.TryIndex<EntityPrototype>(id, out var prototype) || prototype.Abstract)
            return null;

        var factory = EntityManager.ComponentFactory;
        var webbing = prototype.HasComp<WebbingComponent>(factory);
        prototype.TryComp(out ClothingComponent? clothing, factory);
        if (clothing == null && !webbing || prototype.HasComp<GunComponent>(factory))
            return null;

        // Headsets stay with the job, so one never stands in for what else goes on an ear.
        if (prototype.HasComp<HeadsetComponent>(factory))
            return null;

        prototype.TryComp(out StorageComponent? storage, factory);
        // A knife goes in a boot or pouch, but it is still a weapon.
        if (storage == null && prototype.HasComp<MeleeWeaponComponent>(factory))
            return null;

        var slots = clothing?.Slots ?? SlotFlags.NONE;
        if (!webbing)
        {
            // Neckwear is badges, medals and tools rather than kit.
            slots &= ~SlotFlags.NECK;
            if (slots == SlotFlags.NONE)
                return null;

            // A machete or launcher slung on the back, or a radio on the belt.
            if ((slots & ~CarryingSlots) == 0 && storage == null && !prototype.HasComp<ItemSlotsComponent>(factory))
                return null;
        }

        var profile = new GearProfile { Slots = slots, Webbing = webbing };
        if (storage != null)
        {
            var cell = prototype.TryComp(out FixedItemSizeStorageComponent? fixedSize, factory)
                ? Math.Max(1, fixedSize.Size.X * fixedSize.Size.Y)
                : 1;
            profile.Cells = Math.Max(1, storage.Grid.GetArea() / cell);
            foreach (var tag in storage.Whitelist?.Tags ?? new())
            {
                profile.Holds.Add(tag);
            }

            foreach (var component in storage.Whitelist?.Components ?? Array.Empty<string>())
            {
                profile.Holds.Add(component);
            }
        }

        if (prototype.TryComp(out CMArmorComponent? armor, factory))
            profile.Armor = new[] { armor.XenoArmor, armor.Bullet, armor.Melee, armor.ExplosionArmor };

        profile.Components.UnionWith(prototype.Components.Keys);
        foreach (var (parent, _) in _prototypes.EnumerateAllParents<EntityPrototype>(id))
        {
            profile.Parents.Add(parent);
        }

        foreach (System.Text.RegularExpressions.Match word in WordPattern.Matches($"{prototype.Name} {id}"))
        {
            var text = word.Value.ToLowerInvariant();
            if (!CommonWords.Contains(text))
                profile.Words.Add(text);
        }

        return profile;
    }

    /// <summary>The words of a name or a CamelCase ID, numbers left out.</summary>
    private static readonly Regex WordPattern = new("[A-Z]+(?![a-z])|[A-Z]?[a-z]+", RegexOptions.Compiled);

    private sealed class GearProfile
    {
        public SlotFlags Slots;
        public bool Webbing;

        /// <summary>How many item cells it has, 0 when it isn't storage.</summary>
        public int Cells;

        public int[] Armor = new int[4];

        /// <summary>The tags and components its storage is limited to.</summary>
        public readonly HashSet<string> Holds = new();
        public readonly HashSet<string> Components = new();
        public readonly HashSet<string> Parents = new();
        public readonly HashSet<string> Words = new();
    }

    #region Weapons, attachments and ammo

    /// <summary>
    ///     The guns stocked here that the player could have instead of <paramref name="wanted"/>, most alike first.
    ///     Empty when it is stocked as itself or isn't a gun.
    /// </summary>
    private List<Match> FindWeapons(Seller seller, string wanted)
    {
        if (seller.Free || seller.Sold.ContainsKey(wanted) || GetWeapon(wanted) is not { } weapon)
            return new List<Match>();

        var matches = new List<Match>();
        foreach (var (proto, cost) in seller.Sold)
        {
            if (GetWeapon(proto) is { } other && CanStandIn(weapon, other))
                matches.Add(new Match(proto, Overlap(weapon.Words, other.Words) + Overlap(weapon.Parents, other.Parents) - cost, false));
        }

        return matches.OrderByDescending(m => m.Score).ThenBy(m => m.Proto, StringComparer.Ordinal).ToList();
    }

    /// <summary>A sidearm for a sidearm, and loaded the same way, so there is something to turn its ammo into.</summary>
    private static bool CanStandIn(WeaponProfile wanted, WeaponProfile other)
    {
        return wanted.Sidearm == other.Sidearm && wanted.Magazine == other.Magazine;
    }

    /// <summary>
    ///     A copy of <paramref name="loadout"/> with what the player chose in place of guns, attachments and ammo they
    ///     can't get here, and ammo to fit those guns. What each could be goes in <see cref="Seller.Parts"/>, and
    ///     <paramref name="origins"/> gives the saved item each of the copy's items stands for.
    /// </summary>
    /// <param name="carried">What the user has on them when topping up: a gun they have is used before one they'd buy.</param>
    private CMUSavedLoadout ChooseWeapons(Seller seller, CMUSavedLoadout loadout, Dictionary<string, int>? carried,
        Dictionary<CMULoadoutItem, CMULoadoutItem>? origins = null)
    {
        if (seller.Free)
            return loadout;

        var protos = loadout.Flatten().Select(i => i.Proto).Distinct().ToList();
        var chosen = new Dictionary<string, string>();
        foreach (var proto in protos)
        {
            if (seller.Replacements?.ContainsKey(proto) == true && !Carries(proto) && PickChoice(seller, proto, FindWeapons(seller, proto), carried) is { } gun)
                chosen[proto] = gun;
        }

        var ammo = new Dictionary<string, string>();
        foreach (var proto in protos)
        {
            if (IsAmmo(proto) && ReplaceAmmo(proto) is { } fitting)
                ammo[proto] = fitting;
        }

        foreach (var (wanted, issued) in chosen.Concat(ammo))
        {
            StandIn(wanted, issued);
        }

        var copy = new CMUSavedLoadout { Category = loadout.Category, Name = loadout.Name, Faction = loadout.Faction, Note = loadout.Note };
        foreach (var (slot, item) in loadout.Slots)
        {
            copy.Slots[slot] = CopyItem(item, chosen.GetValueOrDefault(item.Proto) ?? ammo.GetValueOrDefault(item.Proto));
        }

        return copy;

        bool Carries(string proto)
        {
            return carried?.GetValueOrDefault(proto) > 0;
        }

        // One the kit also wants as itself isn't reported as a swap.
        void StandIn(string wanted, string issued)
        {
            if (!protos.Contains(issued))
                seller.StandsFor[issued] = wanted;
        }

        string? ReplaceAmmo(string proto)
        {
            // Ammo that another gun in the kit takes stays as it is.
            var kept = protos.Find(p => !chosen.ContainsKey(p) && (seller.Sold.ContainsKey(p) || Carries(p)) && Takes(p, proto));
            if (kept != null)
            {
                if (seller.Sold.ContainsKey(proto))
                    return null;

                // Not stocked, so it is left out unless they choose other ammo for the gun.
                var others = seller.Parts[proto] = FindAmmo(seller, kept, proto);
                return PickChoice(seller, proto, others, carried);
            }

            var old = protos.Find(p => chosen.ContainsKey(p) && Takes(p, proto));
            if (old == null || seller.Sold.ContainsKey(proto) && Takes(chosen[old], proto))
                return null;

            var fitting = seller.Parts[proto] = FindAmmo(seller, chosen[old], proto);
            return PickChoice(seller, proto, fitting, carried) ?? fitting.Select(m => m.Proto).FirstOrDefault();
        }

        CMULoadoutItem CopyItem(CMULoadoutItem item, string? replacement)
        {
            var proto = replacement ?? item.Proto;
            var made = new CMULoadoutItem
            {
                Proto = proto,
                Container = item.Container,
                Count = replacement == null ? item.Count : null,
                X = item.X,
                Y = item.Y,
                Dir = item.Dir,
                Filled = item.Filled,
            };
            if (origins != null)
                origins[made] = item;

            var gun = GetWeapon(item.Proto) != null;
            var parts = gun && (replacement != null || seller.Sold.ContainsKey(proto) || Carries(proto))
                ? FitContents(seller, item, proto, carried)
                : null;
            if (parts != null)
            {
                foreach (var (part, issued) in parts)
                {
                    if (issued != null)
                        StandIn(part.Proto, issued);
                }
            }

            foreach (var (child, issued) in parts ?? (item.Contents ?? new List<CMULoadoutItem>()).Select(c => (c, (string?) null)))
            {
                // The magazine a gun comes with is free, and fits.
                var own = gun && replacement == null && DefaultContents(proto).ContainsKey(child.Proto);
                (made.Contents ??= new List<CMULoadoutItem>()).Add(CopyItem(child,
                    issued ?? chosen.GetValueOrDefault(child.Proto) ?? (own ? null : ammo.GetValueOrDefault(child.Proto))));
            }

            return made;
        }
    }

    /// <summary>
    ///     The one of the player's choices for <paramref name="wanted"/> to issue: one they carry, else one they can
    ///     buy. One that has run out is still their choice, and the viewer says why they can't have it.
    /// </summary>
    private string? PickChoice(Seller seller, string wanted, List<Match> matches, Dictionary<string, int>? carried)
    {
        var options = IssueOrder(seller, wanted, matches).ToList();
        return options.Find(o => carried?.GetValueOrDefault(o) > 0) ?? options.Find(o => CanBuy(seller, o)) ?? options.FirstOrDefault();
    }

    /// <summary>
    ///     What <paramref name="gun"/> is built with for <paramref name="saved"/>, and what the player chose in place
    ///     of each part: its magazine, the attachments that fit, and its own on the mounts left. When it stands in
    ///     for another gun, attachments it can't have go in <see cref="Seller.Unfit"/>, save for parts the saved
    ///     gun came with.
    /// </summary>
    private List<(CMULoadoutItem Item, string? Issued)> FitContents(Seller seller, CMULoadoutItem saved, string gun, Dictionary<string, int>? carried)
    {
        var fitted = new List<(CMULoadoutItem Item, string? Issued)>();
        var swapped = gun != saved.Proto;
        var mounts = StartingAttachments(gun);
        var builtIn = StartingAttachments(saved.Proto);
        foreach (var child in saved.Contents ?? new List<CMULoadoutItem>())
        {
            if (child.Container is not { } container || !Has<AttachableComponent>(child.Proto))
            {
                if (!swapped || child.Container == SharedGunSystem.MagazineSlot)
                    fitted.Add((child, null));
                else
                    seller.Unfit[child] = CMULoadoutShortage.Unfit;

                continue;
            }

            var own = mounts.GetValueOrDefault(container);
            var fits = Mounts(gun, container, child.Proto);
            if (own == child.Proto || fits && seller.Sold.ContainsKey(child.Proto))
            {
                mounts.Remove(container);
                fitted.Add((child, null));
                continue;
            }

            // The new gun has its own version of what the saved one came with.
            if (swapped && builtIn.GetValueOrDefault(container) == child.Proto)
                continue;

            var options = FindAttachments(seller, gun, container, child.Proto);
            if (seller.Parts.TryGetValue(child.Proto, out var known))
                known.AddRange(options.Where(o => !known.Exists(k => k.Proto == o.Proto)));
            else
                seller.Parts[child.Proto] = options.ToList();

            if (PickChoice(seller, child.Proto, options, carried) is { } issued)
            {
                mounts.Remove(container);
                fitted.Add((child, issued));
            }
            else if (!swapped || fits && own == null)
            {
                fitted.Add((child, null));
            }
            else
            {
                seller.Unfit[child] = fits ? CMULoadoutShortage.NotStocked : CMULoadoutShortage.Unfit;
            }
        }

        if (swapped)
            fitted.AddRange(mounts.Select(m => (new CMULoadoutItem { Proto = m.Value, Container = m.Key }, (string?) null)));

        return fitted;
    }

    /// <summary>The stocked attachments for one mount of <paramref name="gun"/>, most like <paramref name="wanted"/> first.</summary>
    private List<Match> FindAttachments(Seller seller, string gun, string mount, string wanted)
    {
        // A new sling only goes on the mount for slings.
        return Rank(seller, wanted, id => Has<AttachableComponent>(id) &&
            (mount == AttachableHolderSystem.CMUSlingSlot || !Has<CMUSlingComponent>(id)) &&
            Mounts(gun, mount, id));
    }

    private bool IsAmmo(string id)
    {
        return !Has<GunComponent>(id) && (Has<BallisticAmmoProviderComponent>(id) || Has<CartridgeAmmoComponent>(id));
    }

    /// <summary>What is stocked and passes <paramref name="allowed"/>, the most alike in name to <paramref name="wanted"/> first.</summary>
    private List<Match> Rank(Seller seller, string wanted, Func<string, bool> allowed)
    {
        var words = NameWords(wanted);
        return seller.Sold
            .Where(s => s.Key != wanted && allowed(s.Key))
            .Select(s => new Match(s.Key, Overlap(words, NameWords(s.Key)) - s.Value, false))
            .OrderByDescending(m => m.Score)
            .ThenBy(m => m.Proto, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>The attachments a gun spawns with, by their mount.</summary>
    private Dictionary<string, string> StartingAttachments(string gun)
    {
        var starting = new Dictionary<string, string>();
        if (!_prototypes.TryIndex<EntityPrototype>(gun, out var prototype) ||
            !prototype.TryComp(out AttachableHolderComponent? holder, EntityManager.ComponentFactory))
        {
            return starting;
        }

        foreach (var (id, slot) in holder.Slots)
        {
            if (slot.StartingAttachable is { } attachable)
                starting[id] = attachable.Id;
        }

        return starting;
    }

    private bool Mounts(string gun, string mount, string attachment)
    {
        if (!_prototypes.TryIndex<EntityPrototype>(gun, out var prototype) ||
            !prototype.TryComp(out AttachableHolderComponent? holder, EntityManager.ComponentFactory) ||
            !_prototypes.TryIndex<EntityPrototype>(attachment, out var attached))
        {
            return false;
        }

        // Any of a sling's mounts takes it when the rail would. Guns only get the one for slings as they spawn.
        if (mount is AttachableHolderSystem.CMUSlingSlot or AttachableHolderSystem.CMUSlingUnderbarrelSlot &&
            attached.HasComp<CMUSlingComponent>(EntityManager.ComponentFactory))
        {
            mount = AttachableHolderSystem.CMUSlingRailSlot;
        }

        foreach (var (id, slot) in holder.Slots)
        {
            if (id == mount)
                return !slot.Locked && _whitelist.IsWhitelistPass(slot.Whitelist, attached);
        }

        return false;
    }

    /// <summary>Whether <paramref name="ammo"/> can be loaded into <paramref name="gun"/>.</summary>
    private bool Takes(string gun, string ammo)
    {
        return GetWeapon(gun)?.Ammo is { } whitelist &&
               _prototypes.TryIndex<EntityPrototype>(ammo, out var prototype) &&
               _whitelist.IsValid(whitelist, prototype);
    }

    /// <summary>The stocked ammo for <paramref name="gun"/>, most like <paramref name="wanted"/> first: armor-piercing for armor-piercing.</summary>
    private List<Match> FindAmmo(Seller seller, string gun, string wanted)
    {
        return Rank(seller, wanted, id => Takes(gun, id) && !IsEmpty(id));
    }

    private bool IsEmpty(string magazine)
    {
        return _prototypes.TryIndex<EntityPrototype>(magazine, out var prototype) &&
               prototype.TryComp(out BallisticAmmoProviderComponent? provider, EntityManager.ComponentFactory) &&
               provider.Proto == null;
    }

    private HashSet<string> NameWords(string id)
    {
        if (_nameWords.TryGetValue(id, out var known))
            return known;

        if (!_prototypes.TryIndex<EntityPrototype>(id, out var prototype))
            return new HashSet<string>();

        return _nameWords[id] = WordPattern.Matches(prototype.Name).Select(w => w.Value.ToLowerInvariant()).ToHashSet();
    }

    /// <summary>What a prototype is as a weapon; null for anything but a gun a person carries.</summary>
    private WeaponProfile? GetWeapon(string id)
    {
        if (_weapons.TryGetValue(id, out var known))
            return known;

        // Clients name items too, so only real ones are remembered.
        if (!_prototypes.HasIndex<EntityPrototype>(id))
            return null;

        return _weapons[id] = CreateWeapon(id);
    }

    private WeaponProfile? CreateWeapon(string id)
    {
        var factory = EntityManager.ComponentFactory;
        if (!_prototypes.TryIndex<EntityPrototype>(id, out var prototype) ||
            prototype.Abstract ||
            !prototype.HasComp<GunComponent>(factory) ||
            prototype.HasComp<AttachableComponent>(factory) ||
            !prototype.TryComp(out ClothingComponent? clothing, factory))
        {
            return null;
        }

        EntityWhitelist? ammo = null;
        var magazine = false;
        if (prototype.TryComp(out ItemSlotsComponent? slots, factory))
        {
            foreach (var (slot, definition) in slots.Slots)
            {
                if (slot != SharedGunSystem.MagazineSlot)
                    continue;

                magazine = true;
                ammo = definition.Whitelist;
            }
        }

        if (magazine)
        {
            // Its magazines are its ammo, whatever else it has.
        }
        else if (prototype.TryComp(out BallisticAmmoProviderComponent? ballistic, factory))
            ammo = ballistic.Whitelist;
        else if (prototype.TryComp(out RevolverAmmoProviderComponent? revolver, factory))
            ammo = revolver.Whitelist;

        var profile = new WeaponProfile
        {
            Magazine = magazine,
            Ammo = ammo,
            Sidearm = (clothing.Slots & SlotFlags.BELT) != 0 && (clothing.Slots & SlotFlags.BACK) == 0,
        };
        profile.Words.UnionWith(NameWords(id));
        profile.Parents.UnionWith(_prototypes.EnumerateAllParents<EntityPrototype>(id).Select(p => p.id));
        return profile;
    }

    private sealed class WeaponProfile
    {
        /// <summary>Fed by magazines, rather than loaded by hand.</summary>
        public bool Magazine;

        /// <summary>Goes on a belt but not on the back.</summary>
        public bool Sidearm;
        public EntityWhitelist? Ammo;
        public readonly HashSet<string> Words = new();
        public readonly HashSet<string> Parents = new();
    }

    #endregion

    #region Chevrons and patches

    private bool IsPatch(string id)
    {
        return _prototypes.TryIndex<EntityPrototype>(id, out var prototype) &&
               prototype.TryComp(out UniformAccessoryComponent? accessory, EntityManager.ComponentFactory) &&
               accessory.Category == PatchCategory;
    }

    /// <summary>
    ///     The chevron the user wears, else the one their job and playtime give them. Null for those without ranks,
    ///     and for admin ghosts, whose kits are for someone else and come as saved.
    /// </summary>
    private string? OwnChevron(Seller seller)
    {
        if (seller.ChevronKnown)
            return seller.Chevron;

        seller.ChevronKnown = true;
        if (_access.IsAdminGhost(seller.User))
            return null;

        var worn = _inventory.GetSlotEnumerator(seller.User);
        while (worn.NextItem(out var item))
        {
            if (!TryComp(item, out UniformAccessoryHolderComponent? holder) ||
                !_container.TryGetContainer(item, holder.ContainerId, out var container))
            {
                continue;
            }

            foreach (var accessory in container.ContainedEntities)
            {
                if (HasComp<RankChangerComponent>(accessory) && MetaData(accessory).EntityPrototype?.ID is { } id)
                    return seller.Chevron = id;
            }
        }

        return seller.Chevron = _access.GetJob(seller.User) is { } job ? _chevrons.GetIssuedChevron(seller.User, job)?.Id : null;
    }

    /// <summary>
    ///     Issues the user's own chevron. It costs nothing, as the vendors only stock the lowest rank, and only
    ///     they can wear it, so printing kits doesn't hand out ranks.
    /// </summary>
    private EntityUid IssueChevron(Seller seller, string chevron)
    {
        var item = SpawnAtPosition(chevron, seller.Drop);
        if (TryComp(item, out UniformAccessoryComponent? accessory))
        {
            accessory.User = GetNetEntity(seller.User);
            Dirty(item, accessory);
        }

        seller.Result.Bought++;
        RaiseVended(seller, item, null);
        return item;
    }

    /// <summary>The patches the vendors stock that could go in place of one they don't, each used once in a kit.</summary>
    private IEnumerable<string> StockedPatches(Seller seller, string wanted)
    {
        return seller.Sold.ContainsKey(wanted) || !IsPatch(wanted)
            ? Enumerable.Empty<string>()
            : seller.Sold.Keys.Where(id => !seller.Patches.Contains(id) && IsPatch(id)).ToList();
    }

    /// <summary>
    ///     Whether <paramref name="item"/>, issued in place of another uniform, keeps the patches it came with
    ///     instead of the saved ones.
    /// </summary>
    private bool KeepOwnPatches(Seller seller, EntityUid item, CMULoadoutItem recorded)
    {
        if (MetaData(item).EntityPrototype?.ID == recorded.Proto ||
            recorded.Contents?.Exists(c => IsPatch(c.Proto)) != true ||
            !TryComp(item, out UniformAccessoryHolderComponent? holder) ||
            !_container.TryGetContainer(item, holder.ContainerId, out var container))
        {
            return false;
        }

        var patches = container.ContainedEntities
            .Where(e => MetaData(e).EntityPrototype?.ID is { } id && IsPatch(id))
            .ToList();
        seller.Kept.UnionWith(patches);
        return patches.Count > 0;
    }

    /// <summary>The patches a uniform comes with.</summary>
    private List<string> StartingPatches(string uniform)
    {
        return _prototypes.TryIndex<EntityPrototype>(uniform, out var prototype) &&
               prototype.TryComp(out UniformAccessoryHolderComponent? holder, EntityManager.ComponentFactory) &&
               holder.StartingAccessories is { } starting
            ? starting.Select(p => p.Id).Where(IsPatch).ToList()
            : new List<string>();
    }

    #endregion

    private bool Has<T>(string id) where T : IComponent, new()
    {
        return _prototypes.TryIndex<EntityPrototype>(id, out var prototype) && prototype.HasComp<T>(EntityManager.ComponentFactory);
    }
}
