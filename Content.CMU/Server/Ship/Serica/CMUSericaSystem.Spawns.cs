using System.Linq;
using Content.Server.CMU14.Roles;
using Content.Server.GameTicking;
using Content.Server.Station.Systems;
using Content.Shared._RMC14.Marines.Squads;
using Content.Shared.CMU14;
using Content.Shared.CMU14.Round.Roles;
using Content.Shared.CMU14.Ship.Serica;
using Content.Shared.CMU14.Squads.Preference;
using Content.Shared.Roles;

namespace Content.Server.CMU14.Ship.Serica;

public enum SericaSquad : byte
{
    None,
    Alpha,
    Bravo,
    Charlie,
    Delta,
}

/// <summary>CM13 start and late-join landmarks can share a tile, even for different squads.</summary>
[RegisterComponent]
public sealed partial class CMUSericaCrewSpawnComponent : Component
{
    [DataField]
    public string Role = "SquadRifleman";

    [DataField]
    public SericaSquad Squad;

    [DataField]
    public bool LateJoin;

    [DataField]
    public SericaSquad LateJoinSquad;

    public long LastUsed;
}

public sealed partial class CMUSericaSystem
{
    [Dependency] private StationSpawningSystem _spawning = default!;
    [Dependency] private RoundJobProfileSystem _profiles = default!;
    [Dependency] private SquadSystem _squads = default!;
    private long _spawnOrder;

    private void OnCrewSpawning(PlayerSpawningEvent args)
        => SpawnCrewAtBerth(args, _ticker.RunLevel == GameRunLevel.InRound);

    internal void SpawnCrewAtBerth(PlayerSpawningEvent args, bool late)
    {
        if (args.SpawnResult != null || args.Job is not { } id ||
            !_prototypes.TryIndex(id, out JobPrototype? job) || _round.GetSelectedPlanet() is not { } planet)
            return;

        var faction = _profiles.GetRoundSide(job) switch
        {
            RoundJobSide.Govfor when planet.GovforInShip => "govfor",
            RoundJobSide.Opfor when planet.OpforInShip => "opfor",
            _ => null,
        };
        if (faction == null)
            return;

        var berths = new List<Entity<CMUSericaCrewSpawnComponent>>();
        var points = EntityQueryEnumerator<CMUSericaCrewSpawnComponent, TransformComponent>();
        while (points.MoveNext(out var uid, out var point, out var xform))
        {
            if (HasComp<CMUSericaDeckComponent>(xform.GridUid) &&
                TryComp<ShipFactionComponent>(xform.GridUid, out var side) &&
                string.Equals(side.Faction, faction, StringComparison.OrdinalIgnoreCase))
                berths.Add((uid, point));
        }
        if (berths.Count == 0)
            return;

        var role = CrewRole(job, args);
        var candidates = berths.Where(b => b.Comp.Role == role).ToList();
        if (candidates.Count == 0)
        {
            // Only the original general cryo points may be used by a new, unmapped role.
            candidates = berths.Where(b => b.Comp.LateJoin && b.Comp.Squad != SericaSquad.None).ToList();
        }
        if (candidates.Count == 0)
            return;

        var pointToUse = candidates.MinBy(b => (late && !b.Comp.LateJoin, b.Comp.LastUsed));
        var mob = _spawning.SpawnPlayerMob(Transform(pointToUse).Coordinates, id, args.HumanoidCharacterProfile, args.Station);
        args.SpawnResult = mob;

        // Squad balancing and Foxtrot opt-in happen inside SpawnPlayerMob. Use the actual
        // assignment before handing the mob to the player, never predict it from preferences.
        if (pointToUse.Comp.Squad != SericaSquad.None && _squads.TryGetMemberSquad((mob, null), out var team))
        {
            var squad = CMUPlatoonSquads.GetSlot(MetaData(team).EntityPrototype?.ID) switch
            {
                0 => SericaSquad.Alpha,
                1 => SericaSquad.Bravo,
                2 => SericaSquad.Charlie,
                _ => SericaSquad.Delta, // Foxtrot / Victor use the fourth bay.
            };
            var assigned = late
                ? berths.Where(b => b.Comp.LateJoinSquad == squad)
                : candidates.Where(b => b.Comp.Squad == squad);
            var target = assigned.DefaultIfEmpty(pointToUse).MinBy(b => b.Comp.LastUsed);
            if (target.Owner != pointToUse.Owner)
            {
                _transform.SetCoordinates(mob, Transform(target).Coordinates);
                pointToUse = target;
            }
        }
        pointToUse.Comp.LastUsed = ++_spawnOrder;
    }

    internal static string? CrewRole(JobPrototype job, PlayerSpawningEvent args)
    {
        return job.RoundRole switch
        {
            "VehicleCommander" => "VehicleCrewman",
            "SectionSergeant" => "SquadSergeant",
            "MortarOperator" => "WeaponsSpecialist",
            "DroneOperator" => "AuxiliaryOfficer",
            "BrigadierGeneral" or "AdjutantDress" or "VipEscort" => "JuniorOfficer",
            "DropshipPilot" when job.ID.EndsWith("GunshipPilot", StringComparison.Ordinal) ||
                job.ID.EndsWith("FighterPilot", StringComparison.Ordinal) ||
                job.ID.EndsWith("FighterSystemsOfficer", StringComparison.Ordinal) => "StrikePilot",
            "CombatCorrespondent" when args.HumanoidCharacterProfile?.Loadouts.Values.Any(loadout =>
                loadout.SelectedLoadouts.TryGetValue("CMUAuxiliaryStaffRole", out var staff) &&
                staff.Any(item => item.Prototype.Id == "CMUAuxiliaryStaffMessTechnician")) == true => "MessTechnician",
            _ => job.RoundRole,
        };
    }
}
