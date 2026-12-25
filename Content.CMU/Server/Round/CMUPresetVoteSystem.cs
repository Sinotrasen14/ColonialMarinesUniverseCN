using System.Linq;
using Content.Server.GameTicking;
using Content.Server.GameTicking.Presets;
using Content.Shared.CCVar;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;

namespace Content.Server.CMU14.Round;

public sealed partial class CMUPresetVoteSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    /// <summary>The only gamemodes the vote offers while an admin has locked them, see <see cref="LockPresets"/>.</summary>
    public IReadOnlyList<ProtoId<GamePresetPrototype>> LockedPresets =>
        _cfg.GetCVar(CCVars.GamemodeLockPreset)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(preset => (ProtoId<GamePresetPrototype>) preset)
            .ToList();

    /// <summary>How many more rounds the lock lasts, counting the next one, or null if it lasts until cleared.</summary>
    public int? LockedRounds =>
        _cfg.GetCVar(CCVars.GamemodeLockRounds) is { } rounds && rounds > 0 ? rounds : null;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<GameRunLevelChangedEvent>(OnRunLevelChanged);
    }

    private void OnRunLevelChanged(GameRunLevelChangedEvent ev)
    {
        if (ev.New != GameRunLevel.InRound || ev.Old == GameRunLevel.InRound)
            return;

        if (LockedPresets.Count == 0 || LockedRounds is not { } locked)
            return;

        if (locked <= 1)
            ClearLock();
        else
            _cfg.SetCVar(CCVars.GamemodeLockRounds, locked - 1);
    }

    /// <summary>
    ///     Makes the gamemode vote offer only <paramref name="presets"/> for the next <paramref name="rounds"/> rounds,
    ///     or until the lock is cleared if <paramref name="rounds"/> is null.
    /// </summary>
    public void LockPresets(IEnumerable<ProtoId<GamePresetPrototype>> presets, int? rounds = null)
    {
        _cfg.SetCVar(CCVars.GamemodeLockPreset, string.Join(",", presets.Distinct().Select(preset => preset.Id)));
        _cfg.SetCVar(CCVars.GamemodeLockRounds, rounds is { } count ? Math.Max(1, count) : 0);
    }

    public void ClearLock()
    {
        _cfg.SetCVar(CCVars.GamemodeLockPreset, "");
        _cfg.SetCVar(CCVars.GamemodeLockRounds, 0);
    }

    /// <summary>
    ///     Restricts the gamemode vote to the administrator's locked gamemodes while a lock is active.
    /// </summary>
    public void FilterVotePresets(Dictionary<string, string> presets)
    {
        var offered = new List<GamePresetPrototype>();
        foreach (var locked in LockedPresets)
            if (_prototypes.TryIndex(locked, out var preset))
                offered.Add(preset);

        // A lock whose presets no longer resolve at all falls back to the unlocked behavior.
        if (offered.Count > 0)
        {
            presets.Clear();
            foreach (var preset in offered)
                presets[preset.ID] = Loc.GetString(preset.ModeTitle);
        }
    }
}
