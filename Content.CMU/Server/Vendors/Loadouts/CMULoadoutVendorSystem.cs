using System.Linq;
using System.Text;
using Content.Server.Administration.Logs;
using Content.Shared.CMU14.Vendors.Loadouts;
using Content.Shared.Database;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Popups;
using Content.Shared.Power;
using Content.Shared.Power.EntitySystems;
using Content.Shared.UserInterface;
using Robust.Server.GameObjects;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server.CMU14.Vendors.Loadouts;

/// <summary>
///     The automated loadout vendor: its loadout list, viewer and printing.
/// </summary>
public sealed partial class CMULoadoutVendorSystem : EntitySystem
{
    [Dependency] private CMULoadoutAccessSystem _access = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private CMULoadoutBuilderSystem _builder = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedPowerReceiverSystem _power = default!;
    [Dependency] private CMULoadoutStorageSystem _storage = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<CMULoadoutVendorComponent, ActivatableUIOpenAttemptEvent>(OnOpenAttempt);
        SubscribeLocalEvent<CMULoadoutVendorComponent, MapInitEvent>((Entity<CMULoadoutVendorComponent> ent, ref MapInitEvent _) => UpdatePowered(ent));
        SubscribeLocalEvent<CMULoadoutVendorComponent, PowerChangedEvent>((Entity<CMULoadoutVendorComponent> ent, ref PowerChangedEvent _) => UpdatePowered(ent));
        InitializePublic();
        // Their body still has the vendor open once they leave it.
        SubscribeLocalEvent<CMULoadoutVendorUserComponent, PlayerDetachedEvent>((EntityUid uid, CMULoadoutVendorUserComponent _, PlayerDetachedEvent _) =>
            _ui.CloseUserUis<CMULoadoutVendorUi>(uid));

        Subs.BuiEvents<CMULoadoutVendorComponent>(CMULoadoutVendorUi.Key,
            subs =>
            {
                subs.Event<BoundUIOpenedEvent>(OnOpened);
                subs.Event<BoundUIClosedEvent>(OnClosed);
                subs.Event<CMULoadoutVendorSaveMsg>(OnSave);
                subs.Event<CMULoadoutVendorSelectMsg>(OnSelect);
                subs.Event<CMULoadoutVendorPrintMsg>(OnPrint);
                subs.Event<CMULoadoutVendorOverwriteMsg>(OnOverwrite);
                subs.Event<CMULoadoutVendorDeleteMsg>(OnEdit);
                subs.Event<CMULoadoutVendorMoveMsg>(OnEdit);
                subs.Event<CMULoadoutVendorPinMsg>(OnEdit);
                subs.Event<CMULoadoutVendorImportMsg>(OnImport);
                subs.Event<CMULoadoutVendorImportPickMsg>(OnImportPick);
                subs.Event<CMULoadoutVendorImportConfirmMsg>(OnImportConfirm);
                subs.Event<CMULoadoutVendorRenameMsg>(OnEdit);
                subs.Event<CMULoadoutVendorRemoveItemMsg>(OnEdit);
                subs.Event<CMULoadoutVendorNoteMsg>(OnEdit);
                subs.Event<CMULoadoutVendorDuplicateMsg>(OnEdit);
                subs.Event<CMULoadoutVendorReplaceMsg>(OnReplace);
                subs.Event<CMULoadoutVendorSetPublicMsg>(OnSetPublic);
                subs.Event<CMULoadoutVendorPublicSelectMsg>(OnPublicSelect);
                subs.Event<CMULoadoutVendorPublicPrintMsg>(OnPublicPrint);
                subs.Event<CMULoadoutVendorPublicCopyMsg>(OnPublicCopy);
            });
    }

    private void UpdatePowered(Entity<CMULoadoutVendorComponent> ent)
    {
        var state = _power.IsPowered(ent.Owner) ? CMULoadoutVendorState.On : CMULoadoutVendorState.Off;
        _appearance.SetData(ent, CMULoadoutVendorVisuals.State, state);
    }

    private void OnOpenAttempt(Entity<CMULoadoutVendorComponent> ent, ref ActivatableUIOpenAttemptEvent args)
    {
        if (args.Cancelled)
            return;

        if (CanUse(ent, args.User) is { } refusal)
        {
            _popup.PopupEntity(Loc.GetString(refusal), ent, args.User);
            args.Cancel();
        }
    }

    /// <summary>Null if the user may use the vendor, else the locale id of why not.</summary>
    private string? CanUse(Entity<CMULoadoutVendorComponent> ent, EntityUid user)
    {
        // Admin ghosts have no ID card or job to check.
        if (_access.IsAdminGhost(user) && HasComp<ActorComponent>(user))
            return null;

        if (!HasComp<InventoryComponent>(user) || !HasComp<ActorComponent>(user))
            return "cmu-loadout-vendor-cannot-use";

        if (ent.Comp.RequireOwnId && !_access.HasOwnId(user))
            return "cmu-loadout-vendor-no-id";

        if (ent.Comp.RestrictToCategoryJobs && !ent.Comp.Categories.Any(c => _access.IsInCategory(user, c)))
            return "cmu-loadout-vendor-wrong-job";

        return null;
    }

    private void OnOpened(Entity<CMULoadoutVendorComponent> ent, ref BoundUIOpenedEvent args)
    {
        SendList(ent, args.Actor);
    }

    private void OnClosed(Entity<CMULoadoutVendorComponent> ent, ref BoundUIClosedEvent args)
    {
        if (!TryComp(args.Actor, out CMULoadoutVendorUserComponent? user))
            return;

        user.ImportList = null;
        user.PendingImport = null;
        if (user.User is { } userId)
            UnloadUnused(userId);
    }

    /// <summary>Frees the user's saved loadouts, unless they still have a loadout vendor open.</summary>
    private void UnloadUnused(NetUserId userId)
    {
        var query = EntityQueryEnumerator<CMULoadoutVendorComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            foreach (var actor in _ui.GetActors(uid, CMULoadoutVendorUi.Key))
            {
                if (CompOrNull<CMULoadoutVendorUserComponent>(actor)?.User == userId)
                    return;
            }
        }

        _storage.Unload(userId);
    }

    private void SendList(Entity<CMULoadoutVendorComponent> ent, EntityUid actor)
    {
        if (!TryComp(actor, out ActorComponent? actorComp))
            return;

        var userId = actorComp.PlayerSession.UserId;
        var user = EnsureComp<CMULoadoutVendorUserComponent>(actor);
        user.User = userId;
        var categories = _access.GetUserCategories(actor, ent.Comp.Categories);
        var nextPrint = user.NextPrint;
        var linked = _builder.IsFree(actor, ent.Comp) ? -1 : _builder.CountLinkedVendors(actor, ent, ent.Comp);

        if (!_storage.TryGetLoadouts(userId, out var saved))
        {
            _ui.ServerSendUiMessage(ent.Owner, CMULoadoutVendorUi.Key,
                new CMULoadoutVendorListMsg(false, new List<CMULoadoutSummary>(), categories, nextPrint, linked), actor);

            _storage.EnsureLoaded(userId, ok =>
            {
                if (TerminatingOrDeleted(ent) || !_ui.IsUiOpen(ent.Owner, CMULoadoutVendorUi.Key, actor))
                {
                    UnloadUnused(userId);
                    return;
                }

                if (ok)
                    SendList(ent, actor);
                else
                    _popup.PopupEntity(Loc.GetString("cmu-loadout-vendor-load-failed"), ent, actor, PopupType.MediumCaution);
            });
            return;
        }

        var summaries = Summarize(ent.Comp.Categories, userId, saved);
        var faction = _access.GetFaction(actor);
        _ui.ServerSendUiMessage(ent.Owner, CMULoadoutVendorUi.Key,
            new CMULoadoutVendorListMsg(true, summaries, categories, nextPrint, linked, faction, PublicFor(ent, userId, actor)), actor);
    }

    /// <summary>The user's loadouts that one of <paramref name="roles"/> lists, pinned ones first.</summary>
    private List<CMULoadoutSummary> Summarize(List<ProtoId<CMULoadoutCategoryPrototype>> roles, NetUserId userId, CMUSavedLoadoutList saved)
    {
        var summaries = new List<CMULoadoutSummary>();
        foreach (var loadout in saved.Loadouts.OrderByDescending(l => l.Pinned))
        {
            if (roles.Contains(loadout.Category))
                summaries.Add(new CMULoadoutSummary(loadout.Category, loadout.Name, loadout.CountItems(), loadout.Faction, IsPublic(userId, loadout), loadout.Pinned));
        }

        return summaries;
    }

    private void SendView(Entity<CMULoadoutVendorComponent> ent, EntityUid actor, CMUSavedLoadout loadout)
    {
        var isPublic = TryComp(actor, out ActorComponent? actorComp) && IsPublic(actorComp.PlayerSession.UserId, loadout);
        _ui.ServerSendUiMessage(ent.Owner, CMULoadoutVendorUi.Key,
            new CMULoadoutVendorViewMsg(loadout, isPublic, Stock(ent, actor, loadout)), actor);
    }

    /// <summary>How much of <paramref name="loadout"/> the linked vendors could supply <paramref name="actor"/> now.</summary>
    private CMULoadoutStock? Stock(Entity<CMULoadoutVendorComponent> ent, EntityUid actor, CMUSavedLoadout loadout)
    {
        return _builder.Estimate(actor, ent, loadout, ent.Comp, ReplacementsOf(actor));
    }

    private Dictionary<string, List<string>>? ReplacementsOf(EntityUid actor)
    {
        return TryComp(actor, out ActorComponent? actorComp) && _storage.TryGetLoadouts(actorComp.PlayerSession.UserId, out var saved)
            ? saved.Replacements
            : null;
    }

    /// <summary>Remembers the user's choice. Their viewer then asks for the loadout it shows again.</summary>
    private void OnReplace(Entity<CMULoadoutVendorComponent> ent, ref CMULoadoutVendorReplaceMsg args)
    {
        if (!TryGetSaved(ent, args.Actor, args.Category, out var userId, out var saved))
            return;

        if (!_builder.TrySetReplacement(args.Actor, ent, ent.Comp, saved, args.Wanted, args.Issued))
            return;

        _storage.Save(userId);
        _adminLog.Add(LogType.CMULoadoutVendor, LogImpact.Low,
            $"{ToPrettyString(args.Actor):player} chose {args.Issued ?? "the closest match"} in place of {args.Wanted} in their loadouts");
    }

    /// <summary>Whether a message's sender may still use the vendor, telling them why not.</summary>
    private bool CheckUse(Entity<CMULoadoutVendorComponent> ent, EntityUid actor, out NetUserId userId)
    {
        userId = default;
        if (!TryComp(actor, out ActorComponent? actorComp))
            return false;

        userId = actorComp.PlayerSession.UserId;
        if (CanUse(ent, actor) is not { } refusal)
            return true;

        _popup.PopupEntity(Loc.GetString(refusal), ent, actor);
        return false;
    }

    /// <summary>Common checks for messages about one's own loadouts: still allowed, the tab is on this vendor, loadouts are loaded.</summary>
    private bool TryGetSaved(
        Entity<CMULoadoutVendorComponent> ent,
        EntityUid actor,
        string category,
        out NetUserId userId,
        out CMUSavedLoadoutList saved)
    {
        saved = default!;
        if (!CheckUse(ent, actor, out userId) || !ent.Comp.Categories.Contains(category))
            return false;

        if (!_storage.TryGetLoadouts(userId, out var list))
        {
            _popup.PopupEntity(Loc.GetString("cmu-loadout-vendor-still-loading"), ent, actor);
            return false;
        }

        saved = list;
        return true;
    }

    private static CMUSavedLoadout? Find(CMUSavedLoadoutList saved, string category, string name)
    {
        return saved.Loadouts.FirstOrDefault(l => l.Category == category && l.Name == name);
    }

    private static bool NameTaken(CMUSavedLoadoutList saved, string category, string name)
    {
        return saved.Loadouts.Any(l => l.Category == category && string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Trims, flattens whitespace and caps the length. Empty means invalid.</summary>
    public static string SanitizeName(string name, int max = CMULoadoutSlots.MaxNameLength)
    {
        var builder = new StringBuilder();
        var space = false;
        foreach (var c in name.Trim())
        {
            // Line breaks and tabs are control characters too, but they part words.
            if (char.IsWhiteSpace(c))
            {
                space = true;
                continue;
            }

            if (char.IsControl(c))
                continue;

            if (space && builder.Length > 0)
                builder.Append(' ');

            space = false;
            builder.Append(c);
            if (builder.Length >= max)
                break;
        }

        // The space can put the last letter one over, and an emoji is two characters that can't be split.
        builder.Length = Math.Min(builder.Length, max);
        if (builder.Length > 0 && char.IsHighSurrogate(builder[^1]))
            builder.Length--;

        return builder.ToString().TrimEnd();
    }

    /// <summary><paramref name="name"/>, or "name (2)" and so on if the tab already has one by that name.</summary>
    private static string FreeName(CMUSavedLoadoutList saved, string category, string name)
    {
        name = SanitizeName(name);
        if (name.Length == 0)
            name = "Imported";

        if (!NameTaken(saved, category, name))
            return name;

        for (var i = 2; ; i++)
        {
            var suffix = $" ({i})";
            var candidate = SanitizeName(name, CMULoadoutSlots.MaxNameLength - suffix.Length) + suffix;
            if (!NameTaken(saved, category, candidate))
                return candidate;
        }
    }

    private void OnSave(Entity<CMULoadoutVendorComponent> ent, ref CMULoadoutVendorSaveMsg args)
    {
        var actor = args.Actor;
        if (!TryGetSaved(ent, actor, args.Category, out var userId, out var saved))
            return;

        var name = SanitizeName(args.Name);
        if (name.Length == 0)
        {
            _popup.PopupEntity(Loc.GetString("cmu-loadout-vendor-bad-name"), ent, actor);
            return;
        }

        if (NameTaken(saved, args.Category, name))
        {
            _popup.PopupEntity(Loc.GetString("cmu-loadout-vendor-name-taken", ("name", name)), ent, actor);
            return;
        }

        var slots = _builder.Capture(actor);
        if (slots.Count == 0)
        {
            _popup.PopupEntity(Loc.GetString("cmu-loadout-vendor-nothing-worn"), ent, actor);
            return;
        }

        var loadout = new CMUSavedLoadout
        {
            Category = args.Category,
            Name = name,
            Slots = slots,
            Faction = _access.GetFaction(actor),
        };
        _builder.CompactMeals(loadout);
        if (!TryAdd(ent, actor, userId, saved, loadout))
            return;

        _adminLog.Add(LogType.CMULoadoutVendor, LogImpact.Low,
            $"{ToPrettyString(actor):player} saved loadout \"{loadout.Name}\" under {loadout.Category} with {loadout.CountItems()} items");
        _popup.PopupEntity(Loc.GetString("cmu-loadout-vendor-saved", ("name", name)), ent, actor);
    }

    /// <summary>Saves a new loadout under a free name and shows it, unless the player has as many as they can keep.</summary>
    private bool TryAdd(Entity<CMULoadoutVendorComponent> ent, EntityUid actor, NetUserId userId, CMUSavedLoadoutList saved, CMUSavedLoadout loadout)
    {
        if (FullNotice(saved) is { } full)
        {
            _popup.PopupEntity(full, ent, actor);
            return false;
        }

        loadout.Name = FreeName(saved, loadout.Category, loadout.Name);
        saved.Loadouts.Add(loadout);
        _storage.Save(userId);
        SendList(ent, actor);
        SendView(ent, actor, loadout);
        return true;
    }

    private string? FullNotice(CMUSavedLoadoutList saved)
    {
        return saved.Loadouts.Count >= CMULoadoutSlots.MaxSavedLoadouts
            ? Loc.GetString("cmu-loadout-vendor-full", ("max", CMULoadoutSlots.MaxSavedLoadouts))
            : null;
    }

    private void OnSelect(Entity<CMULoadoutVendorComponent> ent, ref CMULoadoutVendorSelectMsg args)
    {
        if (!TryGetSaved(ent, args.Actor, args.Category, out _, out var saved))
            return;

        if (Find(saved, args.Category, args.Name) is { } loadout)
            SendView(ent, args.Actor, loadout);
    }

    private void OnPrint(Entity<CMULoadoutVendorComponent> ent, ref CMULoadoutVendorPrintMsg args)
    {
        var actor = args.Actor;
        if (!TryGetSaved(ent, actor, args.Category, out _, out var saved) ||
            Find(saved, args.Category, args.Name) is not { } loadout)
        {
            return;
        }

        PrintLoadout(ent, actor, loadout, "saved", args.TopUp);
        // The vendors' stock and the user's points changed, so the viewer's estimate is redone.
        SendView(ent, actor, loadout);
    }

    /// <summary>Prints <paramref name="loadout"/>, the user's own a public one or a default kit.</summary>
    /// <param name="source">Whose it is, for the admin log.</param>
    private void PrintLoadout(Entity<CMULoadoutVendorComponent> ent, EntityUid actor, CMUSavedLoadout loadout, string source, bool topUp)
    {
        var user = EnsureComp<CMULoadoutVendorUserComponent>(actor);
        if (_timing.CurTime < user.NextPrint)
        {
            _popup.PopupEntity(Loc.GetString("cmu-loadout-vendor-reloading"), ent, actor);
            return;
        }

        var result = _builder.Print(actor, ent, loadout, ent.Comp, ReplacementsOf(actor), topUp);
        if (result.Complete)
        {
            _popup.PopupEntity(Loc.GetString("cmu-loadout-vendor-top-up-complete", ("name", loadout.Name)), ent, actor);
            return;
        }

        if (result.Kit == null)
        {
            // Nothing came out, so there is nothing to wait for.
            _popup.PopupEntity(Loc.GetString("cmu-loadout-vendor-print-empty", ("name", loadout.Name)), ent, actor, PopupType.MediumCaution);
            SendList(ent, actor);
            return;
        }

        // Both are at their feet, and stay there with their hands full.
        var missing = result.Unavailable.Concat(result.Invalid).ToList();
        if (missing.Count > 0)
            _hands.TryPickupAnyHand(actor, _builder.WriteShortages(Transform(actor).Coordinates, loadout.Name, Name(actor), missing));

        _hands.TryPickupAnyHand(actor, result.Kit.Value);

        user.NextPrint = _timing.CurTime + ent.Comp.PrintCooldown;
        _audio.PlayPvs(ent.Comp.PrintSound, ent);
        _adminLog.Add(LogType.CMULoadoutVendor,
            $"{ToPrettyString(actor):player} {(topUp ? "topped up" : "printed")} {source} loadout \"{loadout.Name}\" from {ToPrettyString(ent):vendor}. Bought: {Tally(result.Purchases)}. Swapped: {Tally(result.Swapped.Select(s => $"{s.Wanted} for {s.Issued}"))}. Missing: {Tally(missing)}");

        if (missing.Count == 0)
            _popup.PopupEntity(Loc.GetString("cmu-loadout-vendor-printed", ("name", loadout.Name)), ent, actor, PopupType.Medium);
        else
            _popup.PopupEntity(Loc.GetString("cmu-loadout-vendor-printed-missing", ("name", loadout.Name), ("missing", missing.Count)), ent, actor, PopupType.MediumCaution);

        SendList(ent, actor);
    }

    /// <summary>The names listed with how often each comes up, for the admin log.</summary>
    private static string Tally(IEnumerable<string> names)
    {
        var tally = string.Join(", ", names.GroupBy(n => n).Select(g => g.Count() > 1 ? $"{g.Key} x{g.Count()}" : g.Key));
        return tally.Length == 0 ? "nothing" : tally;
    }

    private void OnOverwrite(Entity<CMULoadoutVendorComponent> ent, ref CMULoadoutVendorOverwriteMsg args)
    {
        var actor = args.Actor;
        if (!TryGetSaved(ent, actor, args.Category, out var userId, out var saved) ||
            Find(saved, args.Category, args.Name) is not { } loadout)
        {
            return;
        }

        var slots = _builder.Capture(actor);
        if (slots.Count == 0)
        {
            _popup.PopupEntity(Loc.GetString("cmu-loadout-vendor-nothing-worn"), ent, actor);
            return;
        }

        loadout.Slots = slots;
        _builder.CompactMeals(loadout);
        loadout.Version = CMULoadoutSlots.CurrentVersion;
        // What they wear now is their current platoon's, so the loadout is labelled as theirs.
        loadout.Faction = _access.GetFaction(actor);
        _storage.Save(userId);
        UpdatePublic(userId, actor, loadout);

        _adminLog.Add(LogType.CMULoadoutVendor, LogImpact.Low,
            $"{ToPrettyString(actor):player} overwrote loadout \"{loadout.Name}\" under {loadout.Category}, now {loadout.CountItems()} items");
        _popup.PopupEntity(Loc.GetString("cmu-loadout-vendor-overwritten", ("name", loadout.Name)), ent, actor);
        SendList(ent, actor);
        SendView(ent, actor, loadout);
    }
}
