using Content.Shared._RMC14.Areas;
using Content.Shared._RMC14.Bioscan;
using Content.Shared._RMC14.Marines.Announce;
using Content.Shared._RMC14.Xenonids.Construction;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared._RMC14.Xenonids.ManageHive.Boons;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Robust.Server.Player;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server.CMU14.NuclearWar;

/// <summary>
///     The hive answers the nuke: when the countdown first starts, it grows a cocoon at its core, or by the queen
///     without one. With more than <see cref="KingCocoonPlayers"/> players online it hatches a King five minutes
///     later, otherwise a crusher. The cocoon is the King boon's: destructible, with a vote among the hive for who
///     takes it, and it keeps growing if the countdown is stopped.
/// </summary>
public sealed partial class NuclearWarSystem
{
    [Dependency] private AreaSystem _areas = default!;
    [Dependency] private SharedMarineAnnounceSystem _marineAnnounce = default!;
    [Dependency] private IPlayerManager _players = default!;

    private const int KingCocoonPlayers = 15;
    private static readonly EntProtoId KingCocoon = "CMUNuclearKingCocoon";
    private static readonly EntProtoId CrusherCocoon = "CMUNuclearCrusherCocoon";
    private static readonly EntProtoId King = "RMCXenoKing";

    /// <summary>Grows the hive's cocoon the first time the countdown starts in a round.</summary>
    private void SpawnRoyalCocoon(CMUNuclearWarRuleComponent rule)
    {
        if (rule.CocoonSpawned)
            return;

        rule.CocoonSpawned = true;
        var hive = _distress.TheHive;
        if (!TryComp(hive, out HiveComponent? hiveComp) || CocoonSite(hive, hiveComp) is not { } site)
        {
            Log.Info("Nuclear War: the hive has no core and no queen, so it grows no cocoon.");
            return;
        }

        // One King at a time: with a King alive or already growing, the hive grows a crusher instead.
        var king = _players.PlayerCount > KingCocoonPlayers && !HiveHasKing(hive);
        var cocoon = Spawn(king ? KingCocoon : CrusherCocoon, site);
        _hive.SetHive(cocoon, hive);

        var minutes = (int) Math.Ceiling(Comp<HiveKingCocoonComponent>(cocoon).TimeLeft.TotalMinutes);
        var area = _areas.GetAreaName(cocoon);
        _marineAnnounce.AnnounceToMarines(
            Loc.GetString("cmu-nw-cocoon-marine", ("area", area), ("minutes", minutes)),
            faction: "govfor");
        _xenoAnnounce.AnnounceToHive(EntityUid.Invalid, hive,
            Loc.GetString(king ? "cmu-nw-cocoon-king-xeno" : "cmu-nw-cocoon-crusher-xeno",
                ("area", area), ("minutes", minutes)),
            new BioscanComponent().XenoSound, PopupType.Large);
        Log.Info($"Nuclear War: the hive grows a {(king ? "King" : "crusher")} cocoon at {area} " +
                 $"with {_players.PlayerCount} players online.");
    }

    /// <summary>The hive core, or the queen's position when the hive has no core.</summary>
    private EntityCoordinates? CocoonSite(EntityUid hive, HiveComponent hiveComp)
    {
        var cores = EntityQueryEnumerator<HiveCoreComponent, TransformComponent>();
        while (cores.MoveNext(out var core, out _, out var xform))
        {
            if (_hive.IsMember(core, hive) && !TerminatingOrDeleted(core))
                return xform.Coordinates;
        }

        if (hiveComp.CurrentQueen is { } queen && !TerminatingOrDeleted(queen))
            return Transform(queen).Coordinates;

        return null;
    }

    /// <summary>Whether the hive has a living King, or a cocoon growing one.</summary>
    private bool HiveHasKing(EntityUid hive)
    {
        var cocoons = EntityQueryEnumerator<HiveKingCocoonComponent>();
        while (cocoons.MoveNext(out var uid, out var cocoon))
        {
            if (cocoon.Spawn == King && _hive.IsMember(uid, hive))
                return true;
        }

        var members = EntityQueryEnumerator<HiveMemberComponent, MetaDataComponent>();
        while (members.MoveNext(out var uid, out _, out var meta))
        {
            if (meta.EntityPrototype?.ID == King.Id && _hive.IsMember(uid, hive) &&
                (!TryComp(uid, out MobStateComponent? state) || state.CurrentState != MobState.Dead))
                return true;
        }

        return false;
    }
}
