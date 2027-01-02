using Content.Server.CMU14.Lobby;
using Content.Server.GameTicking;
using Content.Server.Station.Components;
using Content.Server.Station.Systems;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server.CMU14.Round;

public sealed partial class AuRoundSystem
{
    private static readonly ProtoId<JobPrototype>[] GovforFighterJobs =
        ["AU14JobGOVFORFighterPilot", "AU14JobGOVFORFighterSystemsOfficer"];
    private static readonly ProtoId<JobPrototype>[] OpforFighterJobs =
        ["AU14JobOPFORFighterPilot", "AU14JobOPFORFighterSystemsOfficer"];
    private readonly HashSet<(NetUserId User, ProtoId<JobPrototype> Job)> _sericaNotices = new();

    internal bool UsesSerica(bool opfor) => opfor
        ? _selectedPlanet is { OpforInShip: true } && ResolveOpforShip(null) == "CMUSerica"
        : _selectedPlanet is { GovforInShip: true } && ResolveGovforShip(null) == "CMUSerica";

    private IEnumerable<ProtoId<JobPrototype>> UnavailableFighterJobs()
    {
        if (UsesSerica(false))
        {
            foreach (var job in GovforFighterJobs)
                yield return job;
        }
        if (UsesSerica(true))
        {
            foreach (var job in OpforFighterJobs)
                yield return job;
        }
    }

    // Run after the preset, scaling and event rules so none can reintroduce
    // a fighter slot between the ship vote and the round-start roll.
    private void OnSericaJobsReady(CMURoundJobsReadyEvent ev)
    {
        var jobs = EntityManager.System<StationJobsSystem>();
        foreach (var job in UnavailableFighterJobs())
        {
            var stations = EntityQueryEnumerator<StationJobsComponent>();
            while (stations.MoveNext(out var station, out var slots))
            {
                if (!jobs.TrySetJobSlot(station, job.Id, 0, false, slots) &&
                    !jobs.GetRoundStartJobs(station, slots).ContainsKey(job))
                    continue;

                jobs.SetEventRoundStartSlots(station, job, 0, true, 0);
            }
        }
    }

    private void NotifySericaAircrew()
    {
        if (_gameTicker.RunLevel != GameRunLevel.PreRoundLobby)
            return;

        _sericaNotices.RemoveWhere(entry => !UsesSerica(Array.IndexOf(OpforFighterJobs, entry.Job) >= 0));
        foreach (var session in _playerManager.Sessions)
            NotifySericaAircrew(session);
    }

    private void OnSericaProfileChanged(NetUserId userId)
    {
        if (_gameTicker.RunLevel == GameRunLevel.PreRoundLobby && _playerManager.TryGetSessionById(userId, out var session))
            NotifySericaAircrew(session);
    }

    private void NotifySericaAircrew(ICommonSession session)
    {
        if (_gameTicker.RunLevel != GameRunLevel.PreRoundLobby || (!UsesSerica(false) && !UsesSerica(true)) ||
            !_prefsManager.TryGetCachedPreferences(session.UserId, out var preferences) ||
            preferences.SelectedCharacter is not HumanoidCharacterProfile profile)
            return;

        var preset = _selectedPreset?.ID ?? _gameTicker.CurrentPreset?.ID ?? _gameTicker.Preset?.ID;
        foreach (var job in HighSericaFighterPreferences(profile, preset))
        {
            if (!_sericaNotices.Add((session.UserId, job)))
                continue;
            _chatManager.DispatchServerMessage(session, Loc.GetString("cmu-serica-fighter-unavailable",
                ("job", _prototypeManager.Index(job).LocalizedName)));
        }
    }

    internal IEnumerable<ProtoId<JobPrototype>> HighSericaFighterPreferences(HumanoidCharacterProfile profile, string? preset)
    {
        var priorities = profile.GetJobPrioritiesForGamemode(preset);
        foreach (var job in UnavailableFighterJobs())
        {
            if (priorities.TryGetValue(job, out var priority) && priority == JobPriority.High)
                yield return job;
        }
    }

    public override void Shutdown()
    {
        _prefsManager.SelectedCharacterChanged -= OnSericaProfileChanged;
        base.Shutdown();
    }
}
