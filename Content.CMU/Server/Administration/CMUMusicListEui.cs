using System.Linq;
using Content.Server.Administration;
using Content.Server.Administration.Managers;
using Content.Server.CMU14.Audio;
using Content.Server.EUI;
using Content.Shared._RMC14.Rules;
using Content.Shared.Administration;
using Content.Shared.Administration.Logs;
using Content.Shared.CMU14;
using Content.Shared.CMU14.Administration;
using Content.Shared.CMU14.ZLevels.Core.EntitySystems;
using Content.Shared.Database;
using Content.Shared.Eui;
using Robust.Shared.Audio;
using Robust.Shared.ContentPack;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server.CMU14.Administration;

/// <summary>
///     The admin music list: every track under /Audio/Jukebox, played to the GovFor ship, the planet or everyone
///     (the admin previews on their own client). Playback goes through the admin global sound, so stopglobalsound stops it too.
/// </summary>
public sealed partial class CMUMusicListEui : BaseEui
{
    private static readonly ResPath Jukebox = new("/Audio/Jukebox");
    private const string GovforFaction = "govfor";

    /// <summary>Tracks played from the list fade in over this long and out over this long.</summary>
    private const float FadeSeconds = 10f;

    [Dependency] private IAdminManager _admin = default!;
    [Dependency] private ISharedAdminLogManager _adminLog = default!;
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IResourceManager _resources = default!;

    private List<string> _tracks = new();
    private string? _feedback;

    public override void Opened()
    {
        _admin.OnPermsChanged += OnAdminPermsChanged;
        _entities.System<SinotransenMusicSystem>().Changed += StateDirty;
        _tracks = _resources.ContentFindFiles(Jukebox)
            .Where(path => path.Extension is "ogg" or "wav")
            .Select(path => path.ToString())
            .Distinct()
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
            .ToList();
        StateDirty();
    }

    public override void Closed()
    {
        _admin.OnPermsChanged -= OnAdminPermsChanged;
        _entities.System<SinotransenMusicSystem>().Changed -= StateDirty;
    }

    private void OnAdminPermsChanged(AdminPermsChangedEventArgs args)
    {
        if (args.Player == Player && !_admin.HasAdminFlag(Player, AdminFlags.Fun))
            Close();
    }

    public override EuiStateBase GetNewState()
    {
        var music = _entities.System<SinotransenMusicSystem>();
        return new CMUMusicListState(_tracks, _feedback,
            music.NowPlaying(CMUMusicTarget.GovforShip), music.NowPlaying(CMUMusicTarget.Planet));
    }

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);
        if (IsShutDown || !_admin.HasAdminFlag(Player, AdminFlags.Fun))
            return;

        if (msg is not CMUMusicPlayMsg play || !_tracks.Contains(play.Track))
            return;

        var filter = Recipients(play.Target);
        var track = new ResPath(play.Track).FilenameWithoutExtension;
        var target = Loc.GetString(TargetLoc(play.Target));
        if (!filter.Recipients.Any())
        {
            _feedback = Loc.GetString("cmu-admin-music-list-nobody", ("track", track), ("target", target));
            StateDirty();
            return;
        }

        // Sinotransen Music skips anyone whose last track is still playing. Like playglobalsound, only a broadcast
        // belongs in the replay.
        var (played, skipped) = _entities.System<SinotransenMusicSystem>().Play(filter,
            new ResolvedPathSpecifier(new ResPath(play.Track)), FadeSeconds, Channels(play.Target), AudioParams.Default,
            replay: play.Target == CMUMusicTarget.Everyone);
        if (played > 0)
        {
            _adminLog.Add(LogType.Action, LogImpact.Low,
                $"{Player.Name} played {play.Track} to {play.Target} ({played} players, {skipped} still listening) from the music list");
        }

        _feedback = played > 0
            ? Loc.GetString("cmu-admin-music-list-played", ("track", track), ("target", target),
                ("count", played), ("skipped", skipped))
            : Loc.GetString("cmu-admin-music-list-all-listening", ("track", track), ("target", target),
                ("skipped", skipped));
        StateDirty();
    }

    private Filter Recipients(CMUMusicTarget target)
    {
        switch (target)
        {
            case CMUMusicTarget.Everyone:
                return Filter.Broadcast();
            case CMUMusicTarget.GovforShip:
                return PlayersOn(GovforShipMaps());
            case CMUMusicTarget.Planet:
                return PlayersOn(PlanetMaps());
            default:
                return Filter.Empty();
        }
    }

    /// <summary>Maps holding a GovFor ship grid. Empty when this round's map has GovFor start on the planet.</summary>
    private IEnumerable<MapId> GovforShipMaps()
    {
        var query = _entities.EntityQueryEnumerator<ShipFactionComponent, TransformComponent>();
        while (query.MoveNext(out _, out var faction, out var xform))
        {
            if (string.Equals(faction.Faction, GovforFaction, StringComparison.OrdinalIgnoreCase))
                yield return xform.MapID;
        }
    }

    /// <summary>Maps the planet marker sits on, whether it is on the planet's map or its grid.</summary>
    private IEnumerable<MapId> PlanetMaps()
    {
        var query = _entities.EntityQueryEnumerator<RMCPlanetComponent, TransformComponent>();
        while (query.MoveNext(out _, out _, out var xform))
            yield return xform.MapID;
    }

    /// <summary>Everyone on these maps, including the other levels of a multi-level map.</summary>
    private Filter PlayersOn(IEnumerable<MapId> maps)
    {
        var zLevels = _entities.System<CMUSharedZLevelsSystem>();
        var all = new HashSet<MapId>();
        foreach (var map in maps)
        {
            if (map == MapId.Nullspace)
                continue;

            all.Add(map);
            all.UnionWith(zLevels.GetAllNetworkMapIds(map));
        }

        var filter = Filter.Empty();
        foreach (var map in all)
            filter.AddInMap(map, _entities);

        return filter;
    }

    /// <summary>The progress bars a play shows on: playing to everyone covers both the ship and the planet.</summary>
    private static CMUMusicTarget[] Channels(CMUMusicTarget target) => target == CMUMusicTarget.Everyone
        ? [CMUMusicTarget.GovforShip, CMUMusicTarget.Planet]
        : [target];

    private static string TargetLoc(CMUMusicTarget target) => target switch
    {
        CMUMusicTarget.GovforShip => "cmu-admin-music-list-target-govfor-ship",
        CMUMusicTarget.Planet => "cmu-admin-music-list-target-planet",
        _ => "cmu-admin-music-list-target-everyone",
    };
}
