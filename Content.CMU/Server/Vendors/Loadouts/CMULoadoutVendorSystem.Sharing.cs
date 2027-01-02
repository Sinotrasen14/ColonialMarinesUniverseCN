using System.Linq;
using Content.Server.Administration;
using Content.Shared.CMU14.Vendors.Loadouts;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.Popups;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server.CMU14.Vendors.Loadouts;

/// <summary>
///     Loadouts that aren't the user's own.
///     Default kits: <see cref="CMUDefaultLoadoutPrototype"/>, listed for the platoon each is for.
///     Public loadouts: a player can make one of their own loadouts public for the rest of the round, and
///     anyone on the same side sees it under its role at any loadout vendor that has the role,
///     to look over, print or save a copy of. Nothing is stored: the list empties when the round restarts.
///     Importing: another player's saved loadouts are listed to pick from, and the one picked is shown first and saved once
///     confirmed.
/// </summary>
/// <remarks>
///     The public list keeps its own copy of each kit, refreshed when the owner overwrites it, so kits stay
///     available after their owner closes the vendor and their saved loadouts leave the cache.
/// </remarks>
public sealed partial class CMULoadoutVendorSystem
{
    [Dependency] private IPlayerLocator _locator = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    private readonly Dictionary<int, CMUPublicLoadout> _public = new();
    private int _nextPublicId = 1;

    /// <summary>Default kits, with IDs below zero so they never meet a public one's.</summary>
    private readonly Dictionary<int, CMUPublicLoadout> _defaults = new();

    private static readonly TimeSpan ImportCooldown = TimeSpan.FromSeconds(3);

    /// <summary>Players an admin stopped from sharing for the rest of the round, with their usernames.</summary>
    private readonly Dictionary<NetUserId, string> _sharingBlocked = new();

    private void InitializePublic()
    {
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ =>
        {
            _public.Clear();
            _nextPublicId = 1;
            _sharingBlocked.Clear();
            PublicChanged?.Invoke();
        });
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(args =>
        {
            if (args.WasModified<CMUDefaultLoadoutPrototype>())
                LoadDefaults();
        });
        LoadDefaults();
    }

    private void LoadDefaults()
    {
        _defaults.Clear();
        foreach (var proto in _prototypes.EnumeratePrototypes<CMUDefaultLoadoutPrototype>().OrderBy(p => p.ID, StringComparer.Ordinal))
        {
            var id = -1 - _defaults.Count;
            _defaults[id] = new CMUPublicLoadout(id, default)
            {
                Default = true,
                Loadout = new CMUSavedLoadout
                {
                    Category = proto.Category,
                    Name = Loc.GetString(proto.Name),
                    // As the user's own platoon is given.
                    Faction = proto.Platoon.ToUpperInvariant(),
                    Note = proto.Note is { } note ? Loc.GetString(note) : null,
                    Slots = proto.Slots,
                },
            };
        }
    }

    /// <summary>Every loadout made public this round.</summary>
    public IReadOnlyCollection<CMUPublicLoadout> PublicLoadouts => _public.Values;

    /// <summary>Who may not share this round, by username.</summary>
    public IReadOnlyDictionary<NetUserId, string> SharingBlocked => _sharingBlocked;

    /// <summary>What is public or who may share changed.</summary>
    public event Action? PublicChanged;

    /// <summary>
    ///     Makes a copy of <paramref name="loadout"/> public for the rest of the round as
    ///     <paramref name="owner"/>'s, or refreshes the copy if it already is. Returns its ID.
    /// </summary>
    public int MakePublic(NetUserId owner, string ownerName, CMUSavedLoadout loadout, bool refresh = true, string? username = null, string? side = null)
    {
        var entry = FindPublic(owner, loadout.Category, loadout.Name) ?? new CMUPublicLoadout(_nextPublicId++, owner);
        entry.OwnerName = ownerName;
        entry.Side = side;
        if (username != null)
            entry.OwnerUsername = username;
        entry.Loadout = CMULoadoutStorageSystem.Copy(loadout);
        _public[entry.Id] = entry;
        if (refresh)
            RefreshOpenVendors();

        return entry.Id;
    }

    /// <summary>Takes a public loadout down, for admins. Returns what was removed, or null if there was none.</summary>
    public CMUPublicLoadout? RemovePublic(int id)
    {
        if (!_public.Remove(id, out var entry))
            return null;

        RefreshOpenVendors();
        return entry;
    }

    /// <summary>
    ///     Stops <paramref name="user"/> sharing loadouts for the rest of the round, taking down what they
    ///     share now, or lets them share again. Returns how many loadouts were taken down.
    /// </summary>
    public int SetSharingBlocked(NetUserId user, bool blocked, string username)
    {
        if (!blocked)
        {
            _sharingBlocked.Remove(user);
            PublicChanged?.Invoke();
            return 0;
        }

        _sharingBlocked[user] = username;
        var removed = 0;
        foreach (var entry in _public.Values.Where(p => p.Owner == user).ToList())
        {
            _public.Remove(entry.Id);
            removed++;
        }

        RefreshOpenVendors();
        return removed;
    }

    private CMUPublicLoadout? FindPublic(NetUserId owner, string category, string name)
    {
        return _public.Values.FirstOrDefault(p => p.Owner == owner && p.Loadout.Category == category && p.Loadout.Name == name);
    }

    public bool IsPublic(NetUserId owner, CMUSavedLoadout loadout)
    {
        return FindPublic(owner, loadout.Category, loadout.Name) != null;
    }

    /// <summary>Default kits and public loadouts by other players that <paramref name="actor"/> can use at this vendor.</summary>
    private List<CMUPublicLoadoutSummary> PublicFor(Entity<CMULoadoutVendorComponent> ent, NetUserId userId, EntityUid actor)
    {
        var list = new List<CMUPublicLoadoutSummary>();
        foreach (var entry in _defaults.Values.Concat(_public.Values.OrderBy(p => p.Id)))
        {
            var loadout = entry.Loadout;
            if (!entry.Default && entry.Owner == userId ||
                !ent.Comp.Categories.Contains(loadout.Category) ||
                !CanSee(actor, entry))
            {
                continue;
            }

            list.Add(new CMUPublicLoadoutSummary(entry.Id, loadout.Category, loadout.Name, loadout.CountItems(), entry.OwnerName, loadout.Faction, entry.Default));
        }

        return list;
    }

    private bool CanSee(EntityUid actor, CMUPublicLoadout entry)
    {
        if (_access.IsAdminGhost(actor))
            return true;

        var side = _access.GetSide(actor);
        if (!entry.Default)
            return entry.OpenTo(side);

        // With no platoon to go by, such as on a test map, every default kit is listed. Groups outside both sides have none.
        return _access.GetPlatoon(actor) is { } platoon
            ? platoon == entry.Loadout.Faction
            : side is null or "GOVFOR" or "OPFOR";
    }

    private void OnSetPublic(Entity<CMULoadoutVendorComponent> ent, ref CMULoadoutVendorSetPublicMsg args)
    {
        var actor = args.Actor;
        if (!TryGetSaved(ent, actor, args.Category, out var userId, out var saved) ||
            Find(saved, args.Category, args.Name) is not { } loadout)
        {
            return;
        }

        var existing = FindPublic(userId, loadout.Category, loadout.Name);
        if (args.Public)
        {
            if (_sharingBlocked.ContainsKey(userId))
            {
                _popup.PopupEntity(Loc.GetString("cmu-loadout-vendor-public-blocked"), ent, actor);
                return;
            }

            if (existing == null && _public.Values.Count(p => p.Owner == userId) >= CMULoadoutSlots.MaxPublicLoadouts)
            {
                _popup.PopupEntity(Loc.GetString("cmu-loadout-vendor-public-full", ("max", CMULoadoutSlots.MaxPublicLoadouts)), ent, actor);
                return;
            }

            MakePublic(userId, Name(actor), loadout, refresh: false,
                username: CompOrNull<ActorComponent>(actor)?.PlayerSession.Name,
                side: _access.GetSide(actor));

            _adminLog.Add(LogType.CMULoadoutVendor, $"{ToPrettyString(actor):player} made loadout \"{loadout.Name}\" public");
            _popup.PopupEntity(Loc.GetString("cmu-loadout-vendor-made-public", ("name", loadout.Name)), ent, actor);
        }
        else
        {
            if (existing == null)
                return;

            _public.Remove(existing.Id);
            _adminLog.Add(LogType.CMULoadoutVendor, $"{ToPrettyString(actor):player} made loadout \"{loadout.Name}\" private");
            _popup.PopupEntity(Loc.GetString("cmu-loadout-vendor-made-private", ("name", loadout.Name)), ent, actor);
        }

        SendView(ent, actor, loadout);
        RefreshOpenVendors();
    }

    /// <summary>Keeps a public kit in step with a change to the loadout it came from.</summary>
    /// <param name="actor">Its owner's character, if they have one.</param>
    private void UpdatePublic(NetUserId owner, EntityUid? actor, CMUSavedLoadout loadout, CMUPublicLoadout? known = null, bool refresh = true)
    {
        if ((known ?? FindPublic(owner, loadout.Category, loadout.Name)) is not { } entry)
            return;

        if (actor is { } character)
        {
            entry.OwnerName = Name(character);
            // They may be on the other side by now, and the side they left shouldn't see what they change.
            entry.Side = _access.GetSide(character) ?? entry.Side;
        }

        entry.Loadout = CMULoadoutStorageSystem.Copy(loadout);
        if (refresh)
            RefreshOpenVendors();
    }

    /// <summary>Resends the lists of everyone looking at a loadout vendor, after the public list changed.</summary>
    private void RefreshOpenVendors()
    {
        PublicChanged?.Invoke();
        var query = EntityQueryEnumerator<CMULoadoutVendorComponent>();
        while (query.MoveNext(out var uid, out var vendor))
        {
            foreach (var actor in _ui.GetActors(uid, CMULoadoutVendorUi.Key).ToList())
            {
                SendList((uid, vendor), actor);
            }
        }
    }

    /// <summary>The public loadout <paramref name="id"/>, if it is still public and this user may use it here.</summary>
    private bool TryGetPublic(Entity<CMULoadoutVendorComponent> ent, EntityUid actor, int id, out CMUPublicLoadout entry)
    {
        entry = default!;
        if (!CheckUse(ent, actor, out _))
            return false;

        if (!_public.TryGetValue(id, out var found) && !_defaults.TryGetValue(id, out found) ||
            !ent.Comp.Categories.Contains(found.Loadout.Category) ||
            !CanSee(actor, found))
        {
            _popup.PopupEntity(Loc.GetString("cmu-loadout-vendor-public-gone"), ent, actor);
            SendList(ent, actor);
            return false;
        }

        entry = found;
        return true;
    }

    private void SendPublicView(Entity<CMULoadoutVendorComponent> ent, EntityUid actor, CMUPublicLoadout entry)
    {
        _ui.ServerSendUiMessage(ent.Owner, CMULoadoutVendorUi.Key,
            new CMULoadoutVendorPublicViewMsg(entry.Id, entry.Default ? null : entry.OwnerName, entry.Loadout, Stock(ent, actor, entry.Loadout)), actor);
    }

    private void OnPublicSelect(Entity<CMULoadoutVendorComponent> ent, ref CMULoadoutVendorPublicSelectMsg args)
    {
        if (TryGetPublic(ent, args.Actor, args.Id, out var entry))
            SendPublicView(ent, args.Actor, entry);
    }

    /// <summary>Whose kit it is, for the admin log.</summary>
    private static string Describe(CMUPublicLoadout entry)
    {
        return entry.Default ? "default" : $"{entry.OwnerName} ({entry.OwnerUsername})'s public";
    }

    private void OnPublicPrint(Entity<CMULoadoutVendorComponent> ent, ref CMULoadoutVendorPublicPrintMsg args)
    {
        if (!TryGetPublic(ent, args.Actor, args.Id, out var entry))
            return;

        PrintLoadout(ent, args.Actor, entry.Loadout, Describe(entry), args.TopUp);
        SendPublicView(ent, args.Actor, entry);
    }

    private void OnPublicCopy(Entity<CMULoadoutVendorComponent> ent, ref CMULoadoutVendorPublicCopyMsg args)
    {
        var actor = args.Actor;
        if (!TryGetPublic(ent, actor, args.Id, out var entry) ||
            !TryGetSaved(ent, actor, entry.Loadout.Category, out var userId, out var saved))
        {
            return;
        }

        var copy = CMULoadoutStorageSystem.Copy(entry.Loadout);
        if (!TryAdd(ent, actor, userId, saved, copy))
            return;

        _adminLog.Add(LogType.CMULoadoutVendor, $"{ToPrettyString(actor):player} saved a copy of {Describe(entry)} loadout \"{entry.Loadout.Name}\" as \"{copy.Name}\"");
        _popup.PopupEntity(entry.Default
            ? Loc.GetString("cmu-loadout-vendor-default-copied", ("name", copy.Name))
            : Loc.GetString("cmu-loadout-vendor-public-copied", ("owner", entry.OwnerName), ("name", copy.Name)), ent, actor);
    }

    #region Importing

    private void OnImport(Entity<CMULoadoutVendorComponent> ent, ref CMULoadoutVendorImportMsg args)
    {
        var actor = args.Actor;
        if (!CheckUse(ent, actor, out _))
            return;

        var player = args.Player.Trim();
        if (player.Length is 0 or > CMULoadoutSlots.MaxPlayerNameLength || !TakeShareCooldown(ent, actor))
            return;

        Import(ent, actor, player);
    }

    private async void Import(Entity<CMULoadoutVendorComponent> ent, EntityUid actor, string player)
    {
        LocatedPlayerData? located = null;
        try
        {
            located = await _locator.LookupIdByNameAsync(player);
        }
        catch (Exception e)
        {
            Log.Error($"Failed to look up {player} for a loadout import:\n{e}");
        }

        if (TerminatingOrDeleted(ent) || TerminatingOrDeleted(actor))
            return;

        if (located == null)
        {
            _popup.PopupEntity(Loc.GetString("cmu-loadout-vendor-import-no-player", ("player", player)), ent, actor);
            return;
        }

        var theirs = await _storage.Read(located.UserId);
        if (!TerminatingOrDeleted(ent) && !TerminatingOrDeleted(actor))
            ListImports(ent, actor, theirs, located.Username);
    }

    /// <summary>Lists what <paramref name="player"/> has saved under this vendor's roles.</summary>
    private void ListImports(Entity<CMULoadoutVendorComponent> ent, EntityUid actor, CMUSavedLoadoutList? theirs, string player)
    {
        if (!_ui.IsUiOpen(ent.Owner, CMULoadoutVendorUi.Key, actor))
            return;

        if (theirs == null)
        {
            _popup.PopupEntity(Loc.GetString("cmu-loadout-vendor-import-failed", ("player", player)), ent, actor, PopupType.MediumCaution);
            return;
        }

        // Copies, so the two players' loadouts never share objects.
        var loadouts = theirs.Loadouts.Where(l => ent.Comp.Categories.Contains(l.Category)).Select(CMULoadoutStorageSystem.Copy).ToList();
        if (loadouts.Count == 0)
        {
            _popup.PopupEntity(Loc.GetString("cmu-loadout-vendor-import-none", ("player", player)), ent, actor);
            return;
        }

        EnsureComp<CMULoadoutVendorUserComponent>(actor).ImportList = new CMUImportList(ent, loadouts, player);
        var summaries = loadouts.Select(l => new CMULoadoutSummary(l.Category, l.Name, l.CountItems(), l.Faction)).ToList();
        _ui.ServerSendUiMessage(ent.Owner, CMULoadoutVendorUi.Key, new CMULoadoutVendorImportListMsg(player, summaries), actor);
        _adminLog.Add(LogType.CMULoadoutVendor, LogImpact.Low, $"{ToPrettyString(actor):player} listed the {loadouts.Count} saved loadouts of {player} to import from");
    }

    private void OnImportPick(Entity<CMULoadoutVendorComponent> ent, ref CMULoadoutVendorImportPickMsg args)
    {
        var (category, name) = (args.Category, args.Name);
        if (!TryGetSaved(ent, args.Actor, category, out _, out _) ||
            CompOrNull<CMULoadoutVendorUserComponent>(args.Actor)?.ImportList is not { } list ||
            list.Vendor != ent.Owner ||
            list.Loadouts.Find(l => l.Category == category && l.Name == name) is not { } loadout)
        {
            return;
        }

        // A copy again, as the list stays open and the same kit can be picked twice. Nothing is saved until they confirm.
        var pending = new CMUPendingImport(ent, CMULoadoutStorageSystem.Copy(loadout), list.Player);
        EnsureComp<CMULoadoutVendorUserComponent>(args.Actor).PendingImport = pending;
        _ui.ServerSendUiMessage(ent.Owner, CMULoadoutVendorUi.Key, new CMULoadoutVendorImportPreviewMsg(pending.Loadout, pending.Player), args.Actor);
    }

    private void OnImportConfirm(Entity<CMULoadoutVendorComponent> ent, ref CMULoadoutVendorImportConfirmMsg args)
    {
        var actor = args.Actor;
        if (!TryComp(actor, out CMULoadoutVendorUserComponent? user) ||
            user.PendingImport is not { } pending ||
            pending.Vendor != ent.Owner)
        {
            return;
        }

        user.PendingImport = null;
        if (!TryGetSaved(ent, actor, pending.Loadout.Category, out var userId, out var saved))
            return;

        var loadout = pending.Loadout;
        if (!TryAdd(ent, actor, userId, saved, loadout))
            return;

        _adminLog.Add(LogType.CMULoadoutVendor, $"{ToPrettyString(actor):player} imported loadout \"{loadout.Name}\" from {pending.Player}");
        _popup.PopupEntity(Loc.GetString("cmu-loadout-vendor-imported", ("player", pending.Player), ("name", loadout.Name)), ent, actor);
    }

    /// <summary>Importing from a player reads the database, so it has a short cooldown.</summary>
    private bool TakeShareCooldown(Entity<CMULoadoutVendorComponent> ent, EntityUid actor)
    {
        var user = EnsureComp<CMULoadoutVendorUserComponent>(actor);
        if (_timing.CurTime < user.NextImport)
        {
            _popup.PopupEntity(Loc.GetString("cmu-loadout-vendor-import-wait"), ent, actor);
            return false;
        }

        user.NextImport = _timing.CurTime + ImportCooldown;
        return true;
    }

    #endregion
}

/// <summary>A loadout made public this round, as it was when its owner last shared or overwrote it, or a default kit.</summary>
public sealed class CMUPublicLoadout(int id, NetUserId owner)
{
    public readonly int Id = id;
    public readonly NetUserId Owner = owner;

    /// <summary>A default kit, which has no owner.</summary>
    public bool Default;
    public string OwnerName = string.Empty;

    /// <summary>The side its owner shared it from, who alone see it. Null for everyone.</summary>
    public string? Side;

    public bool OpenTo(string? side)
    {
        return Side == null || Side == side;
    }

    /// <summary>The owner's account name, for admins; empty when unknown.</summary>
    public string OwnerUsername = string.Empty;
    public CMUSavedLoadout Loadout = new();
}
