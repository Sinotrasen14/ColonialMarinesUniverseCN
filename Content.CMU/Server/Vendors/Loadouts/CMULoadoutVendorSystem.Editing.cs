using System.Linq;
using Content.Shared.CMU14.Vendors.Loadouts;
using Content.Shared.Database;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server.CMU14.Vendors.Loadouts;

/// <summary>
///     Changing a saved loadout without wearing it: taking items out, a note, its name and place, pinning, duplicating and
///     deleting it. Nothing here can add an item that wasn't saved from someone wearing it.
/// </summary>
public sealed partial class CMULoadoutVendorSystem
{
    /// <param name="Shown">The loadout to show afterwards, if any.</param>
    /// <param name="Notice">What to tell the user, already localized.</param>
    /// <param name="Listed">The list of loadouts changed.</param>
    /// <param name="Shared">What others see of it changed.</param>
    private readonly record struct EditResult(CMUSavedLoadout? Shown = null, string? Notice = null, bool Listed = false, bool Shared = false);

    private void OnEdit<T>(Entity<CMULoadoutVendorComponent> ent, ref T args) where T : CMULoadoutVendorTargetMsg
    {
        var actor = args.Actor;
        if (!TryGetSaved(ent, actor, args.Category, out _, out var saved) ||
            Find(saved, args.Category, args.Name) is not { } loadout ||
            !TryComp(actor, out ActorComponent? actorComp))
        {
            return;
        }

        var result = Edit(actorComp.PlayerSession, ent.Comp.Categories, saved, loadout, args);
        if (result.Notice != null)
            _popup.PopupEntity(result.Notice, ent, actor);

        // The loadout goes to their viewer first: it closes on a list that lacks the one it shows.
        if (result.Shown != null)
            SendView(ent, actor, result.Shown);

        // That sends theirs too.
        if (result.Shared)
            RefreshOpenVendors();
        else if (result.Listed)
            SendList(ent, actor);
    }

    /// <summary>Makes one change to <paramref name="loadout"/>, one of <paramref name="saved"/>, and stores it.</summary>
    /// <param name="roles">The roles the user can file loadouts under where they are.</param>
    private EditResult Edit(ICommonSession user, List<ProtoId<CMULoadoutCategoryPrototype>> roles, CMUSavedLoadoutList saved,
        CMUSavedLoadout loadout, CMULoadoutVendorTargetMsg change)
    {
        return change switch
        {
            CMULoadoutVendorDeleteMsg => Delete(user, saved, loadout),
            CMULoadoutVendorMoveMsg move => Move(user, saved, loadout, move.Up),
            CMULoadoutVendorPinMsg pin => Pin(user, loadout, pin.Pinned),
            CMULoadoutVendorRenameMsg rename => Rename(user, saved, loadout, rename.NewName),
            CMULoadoutVendorNoteMsg note => SetNote(user, loadout, note.Note),
            CMULoadoutVendorRemoveItemMsg remove => RemoveItem(user, loadout, remove.Items, remove.Place),
            CMULoadoutVendorDuplicateMsg duplicate => Duplicate(user, roles, saved, loadout, duplicate.Role, duplicate.NewName),
            _ => default,
        };
    }

    private EditResult Delete(ICommonSession user, CMUSavedLoadoutList saved, CMUSavedLoadout loadout)
    {
        saved.Loadouts.Remove(loadout);
        _storage.Save(user.UserId);
        var shared = FindPublic(user.UserId, loadout.Category, loadout.Name);
        if (shared != null)
            _public.Remove(shared.Id);

        _adminLog.Add(LogType.CMULoadoutVendor, LogImpact.Low, $"{user:player} deleted loadout \"{loadout.Name}\" under {loadout.Category}");
        return new EditResult(null, Loc.GetString("cmu-loadout-vendor-deleted", ("name", loadout.Name)), true, shared != null);
    }

    private EditResult Pin(ICommonSession user, CMUSavedLoadout loadout, bool pinned)
    {
        if (loadout.Pinned == pinned)
            return default;

        loadout.Pinned = pinned;
        _storage.Save(user.UserId);
        return new EditResult(Listed: true);
    }

    /// <summary>
    ///     Swaps with the next loadout up or down under the same role, the order it lists them in. Pinned ones are
    ///     listed first, so they and the rest are each ordered among themselves.
    /// </summary>
    private EditResult Move(ICommonSession user, CMUSavedLoadoutList saved, CMUSavedLoadout loadout, bool up)
    {
        var list = saved.Loadouts;
        var index = list.IndexOf(loadout);
        var step = up ? -1 : 1;
        for (var other = index + step; other >= 0 && other < list.Count; other += step)
        {
            if (list[other].Pinned != loadout.Pinned || list[other].Category != loadout.Category)
                continue;

            (list[index], list[other]) = (list[other], list[index]);
            _storage.Save(user.UserId);
            break;
        }

        return new EditResult(Listed: true);
    }

    private EditResult Rename(ICommonSession user, CMUSavedLoadoutList saved, CMUSavedLoadout loadout, string newName)
    {
        var name = SanitizeName(newName);
        if (name.Length == 0)
            return new EditResult(Notice: Loc.GetString("cmu-loadout-vendor-bad-name"));

        if (name == loadout.Name)
            return default;

        // A change of case alone is the same loadout, so only another loadout's name is taken.
        if (saved.Loadouts.Any(l => l != loadout && l.Category == loadout.Category && string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase)))
            return new EditResult(Notice: Loc.GetString("cmu-loadout-vendor-name-taken", ("name", name)));

        var old = loadout.Name;
        var shared = FindPublic(user.UserId, loadout.Category, old);
        loadout.Name = name;
        _storage.Save(user.UserId);
        if (shared != null)
            UpdatePublic(user.UserId, user.AttachedEntity, loadout, shared, refresh: false);

        _adminLog.Add(LogType.CMULoadoutVendor, $"{user:player} renamed loadout \"{old}\" to \"{name}\"");
        return new EditResult(loadout, Loc.GetString("cmu-loadout-vendor-renamed", ("old", old), ("name", name)), true, shared != null);
    }

    private EditResult SetNote(ICommonSession user, CMUSavedLoadout loadout, string text)
    {
        var note = SanitizeName(text, CMULoadoutSlots.MaxNoteLength);
        if (note == (loadout.Note ?? string.Empty))
            return default;

        loadout.Note = note.Length == 0 ? null : note;
        _adminLog.Add(LogType.CMULoadoutVendor, $"{user:player} set the note of loadout \"{loadout.Name}\" to \"{note}\"");
        return Changed(user, loadout);
    }

    private EditResult RemoveItem(ICommonSession user, CMUSavedLoadout loadout, int count, int place)
    {
        // Changed since they looked, so the place means another item: show them how it is now.
        var items = loadout.Flatten().ToList();
        if (items.Count != count || place < 0 || place >= items.Count)
            return new EditResult(loadout);

        // An empty loadout could do nothing but be deleted.
        var item = items[place];
        if (item.CountItems() >= items.Count)
            return new EditResult(Notice: Loc.GetString("cmu-loadout-vendor-remove-last"));

        if (!loadout.Remove(item))
            return default;

        _adminLog.Add(LogType.CMULoadoutVendor, LogImpact.Low, $"{user:player} took {item.Proto} out of loadout \"{loadout.Name}\"");
        return Changed(user, loadout);
    }

    private EditResult Changed(ICommonSession user, CMUSavedLoadout loadout)
    {
        _storage.Save(user.UserId);
        UpdatePublic(user.UserId, user.AttachedEntity, loadout, refresh: false);
        return new EditResult(loadout, null, true, IsPublic(user.UserId, loadout));
    }

    private EditResult Duplicate(ICommonSession user, List<ProtoId<CMULoadoutCategoryPrototype>> roles, CMUSavedLoadoutList saved,
        CMUSavedLoadout loadout, string role, string newName)
    {
        if (!roles.Contains(role))
            return default;

        var name = SanitizeName(newName);
        if (name.Length == 0)
            return new EditResult(Notice: Loc.GetString("cmu-loadout-vendor-bad-name"));

        if (FullNotice(saved) is { } full)
            return new EditResult(Notice: full);

        var copy = CMULoadoutStorageSystem.Copy(loadout);
        copy.Category = role;
        copy.Name = FreeName(saved, role, name);
        saved.Loadouts.Add(copy);
        _storage.Save(user.UserId);
        _adminLog.Add(LogType.CMULoadoutVendor, LogImpact.Low,
            $"{user:player} duplicated loadout \"{loadout.Name}\" as \"{copy.Name}\" under {copy.Category}");
        return new EditResult(copy, Loc.GetString("cmu-loadout-vendor-duplicated", ("old", loadout.Name), ("name", copy.Name)), true);
    }
}
