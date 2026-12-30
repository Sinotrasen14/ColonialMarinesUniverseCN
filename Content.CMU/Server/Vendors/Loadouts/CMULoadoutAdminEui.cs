using System.Linq;
using Content.Server.Administration;
using Content.Server.Administration.Logs;
using Content.Server.Administration.Managers;
using Content.Server.Chat.Managers;
using Content.Server.EUI;
using Content.Shared.Administration;
using Content.Shared.CMU14.Vendors.Loadouts;
using Content.Shared.Database;
using Content.Shared.Eui;
using Robust.Server.Player;
using Robust.Shared.Console;
using Robust.Shared.Prototypes;

namespace Content.Server.CMU14.Vendors.Loadouts;

/// <summary>
///     The admin window for loadouts: what is public this round, to look over and take down, who may share, and what any
///     player has saved. It never changes saved loadouts.
/// </summary>
public sealed partial class CMULoadoutAdminEui : BaseEui
{
    private const AdminFlags RequiredFlag = AdminFlags.Moderator;

    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IAdminManager _admin = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPlayerLocator _locator = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    private readonly CMULoadoutVendorSystem _vendors;
    private readonly CMULoadoutStorageSystem _storage;

    private CMULoadoutAdminPlayer? _player;
    private List<CMUSavedLoadout> _saved = new();
    private string? _notice;

    /// <summary>Counts lookups, so a slow one can't replace the answer to a later one.</summary>
    private int _lookup;

    public CMULoadoutAdminEui()
    {
        IoCManager.InjectDependencies(this);
        _vendors = _entities.System<CMULoadoutVendorSystem>();
        _storage = _entities.System<CMULoadoutStorageSystem>();
    }

    public override void Opened()
    {
        base.Opened();
        _vendors.PublicChanged += StateDirty;
        _admin.OnPermsChanged += OnPermsChanged;
        StateDirty();
    }

    public override void Closed()
    {
        base.Closed();
        _vendors.PublicChanged -= StateDirty;
        _admin.OnPermsChanged -= OnPermsChanged;
    }

    private void OnPermsChanged(AdminPermsChangedEventArgs args)
    {
        if (args.Player == Player && !_admin.HasAdminFlag(Player, RequiredFlag))
            Close();
    }

    public override EuiStateBase GetNewState()
    {
        var shared = _vendors.PublicLoadouts
            .OrderBy(p => p.Id)
            .Select(p => Entry(p.Id, new CMULoadoutAdminPlayer(p.Owner, p.OwnerUsername), p.OwnerName, p.Loadout))
            .ToList();
        var blocked = _vendors.SharingBlocked.Select(p => new CMULoadoutAdminPlayer(p.Key, p.Value)).ToList();
        var saved = _player is { } player
            ? _saved.Select(l => Entry(0, player, string.Empty, l)).ToList()
            : new List<CMULoadoutAdminEntry>();
        return new CMULoadoutAdminEuiState(shared, blocked, _player, saved, _notice);
    }

    private CMULoadoutAdminEntry Entry(int id, CMULoadoutAdminPlayer owner, string character, CMUSavedLoadout loadout)
    {
        var isPublic = id != 0 || _vendors.IsPublic(owner.User, loadout);
        var summary = new CMULoadoutSummary(loadout.Category, loadout.Name, loadout.CountItems(), loadout.Faction, isPublic);
        var gone = loadout.Flatten().Count(item => !_prototypes.HasIndex<EntityPrototype>(item.Proto));
        return new CMULoadoutAdminEntry(id, owner, character, summary, loadout.Note, gone);
    }

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);
        if (IsShutDown || !_admin.HasAdminFlag(Player, RequiredFlag))
            return;

        switch (msg)
        {
            case CMULoadoutAdminLookupMsg lookup:
                Lookup(lookup.Player);
                break;
            case CMULoadoutAdminSelectMsg select:
                Select(select);
                break;
            case CMULoadoutAdminRemoveMsg remove:
                Remove(remove.Id);
                break;
            case CMULoadoutAdminBlockMsg block:
                Block(block.Player, block.Blocked);
                break;
        }
    }

    public async void Lookup(string name)
    {
        name = name.Trim();
        if (name.Length is 0 or > CMULoadoutSlots.MaxPlayerNameLength)
            return;

        var lookup = ++_lookup;
        LocatedPlayerData? located = null;
        string? error = null;
        try
        {
            located = await _locator.LookupIdByNameOrIdAsync(name);
        }
        catch (Exception e)
        {
            error = Loc.GetString("cmu-loadout-admin-lookup-failed", ("player", name), ("error", e.Message));
        }

        if (located == null)
        {
            Show(null, new List<CMUSavedLoadout>(), error ?? Loc.GetString("cmu-loadout-admin-no-player", ("player", name)));
            return;
        }

        var player = new CMULoadoutAdminPlayer(located.UserId, located.Username);
        if (await _storage.Read(located.UserId) is not { } saved)
        {
            Show(player, new List<CMUSavedLoadout>(), Loc.GetString("cmu-loadout-admin-read-failed", ("player", player.Username)));
            return;
        }

        // Copies, as they may go on to change them.
        if (Show(player, saved.Loadouts.Select(CMULoadoutStorageSystem.Copy).ToList(), null))
            _adminLog.Add(LogType.CMULoadoutVendor, LogImpact.Low, $"{Player:admin} looked at {player.Username}'s saved loadouts");

        bool Show(CMULoadoutAdminPlayer? shown, List<CMUSavedLoadout> loadouts, string? notice)
        {
            if (IsShutDown || lookup != _lookup)
                return false;

            _player = shown;
            _saved = loadouts;
            _notice = notice;
            StateDirty();
            return true;
        }
    }

    private void Select(CMULoadoutAdminSelectMsg msg)
    {
        if (msg.Id != 0)
        {
            if (_vendors.PublicLoadouts.FirstOrDefault(p => p.Id == msg.Id) is { } entry)
                SendMessage(new CMULoadoutAdminViewMsg(entry.Loadout, entry.OwnerName));

            return;
        }

        if (_player is { } player && _saved.Find(l => l.Category == msg.Category && l.Name == msg.Name) is { } loadout)
            SendMessage(new CMULoadoutAdminViewMsg(loadout, player.Username));
    }

    private void Remove(int id)
    {
        if (_vendors.RemovePublic(id) is not { } entry)
            return;

        _adminLog.Add(LogType.CMULoadoutVendor, LogImpact.Medium,
            $"{Player:admin} took down {entry.OwnerName} ({entry.OwnerUsername})'s public loadout \"{entry.Loadout.Name}\"");
        if (_players.TryGetSessionById(entry.Owner, out var owner))
            _chat.DispatchServerMessage(owner, Loc.GetString("cmu-loadout-public-removed-notice", ("name", entry.Loadout.Name)));
    }

    private void Block(CMULoadoutAdminPlayer player, bool blocked)
    {
        // The name comes from the client, so only players the window showed.
        var known = _player == player ||
                    _vendors.SharingBlocked.GetValueOrDefault(player.User) == player.Username ||
                    _vendors.PublicLoadouts.Any(p => p.Owner == player.User && p.OwnerUsername == player.Username);
        if (!known || _vendors.SharingBlocked.ContainsKey(player.User) == blocked)
            return;

        var removed = _vendors.SetSharingBlocked(player.User, blocked, player.Username);
        _adminLog.Add(LogType.CMULoadoutVendor, LogImpact.Medium,
            $"{Player:admin} {(blocked ? "blocked" : "unblocked")} {player.Username} from sharing loadouts, taking down {removed}");
        if (blocked && _players.TryGetSessionById(player.User, out var session))
            _chat.DispatchServerMessage(session, Loc.GetString("cmu-loadout-public-blocked-notice"));
    }
}

/// <summary>Opens the <see cref="CMULoadoutAdminEui"/>, on a player's saved loadouts if one is named.</summary>
[AdminCommand(AdminFlags.Moderator)]
public sealed partial class CMULoadoutAdminCommand : IConsoleCommand
{
    [Dependency] private EuiManager _eui = default!;
    [Dependency] private IPlayerManager _players = default!;

    public string Command => "loadoutadmin";
    public string Description => Loc.GetString("cmu-loadout-admin-command-description");
    public string Help => Loc.GetString("cmu-loadout-admin-command-help");

    public void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (shell.Player is not { } player)
        {
            shell.WriteError(Loc.GetString("shell-cannot-run-command-from-server"));
            return;
        }

        var window = new CMULoadoutAdminEui();
        _eui.OpenEui(window, player);
        if (args.Length > 0)
            window.Lookup(args[0]);
    }

    public CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length == 1
            ? CompletionResult.FromHintOptions(_players.Sessions.Select(s => s.Name), Loc.GetString("cmu-loadout-admin-command-arg-player"))
            : CompletionResult.Empty;
    }
}
