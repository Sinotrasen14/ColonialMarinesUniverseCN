using Content.Server.CMU14.Xenomorphs.Swarm;

namespace Content.Server.CMU14.Xenomorphs.Runner;

public sealed partial class CMURunnerCombatComponent
{
    /// <summary>CNCMU: the AI hive moves this xeno for now, as it is not in a fight.</summary>
    public bool Paused;
}

/// <summary>Lets the AI hive hand a xeno over for a fight, and take it back afterwards.</summary>
public sealed partial class CMURunnerCombatSystem
{
    [Dependency] private CMUQueenSwarmSystem _aiHive = default!;

    public void StartFight(EntityUid uid, CMURunnerCombatComponent brain, EntityUid target)
    {
        StartMarch(uid, brain);
        brain.Target = target;
        brain.LastSeen = _xform.GetMoverCoordinates(target);
        brain.SeenAt = _time.CurTime;
    }

    /// <summary>Has it go with its pack, and fight whoever it meets.</summary>
    public void StartMarch(EntityUid uid, CMURunnerCombatComponent brain)
    {
        brain.Paused = false;
        brain.NextThink = _time.CurTime;

        // The AI hive has its own builders, and limits on what they build. Its other drones only fight.
        var team = EnsureComp<CMUCasteCoordinationComponent>(uid);
        if (TryComp(uid, out CMUCasteCombatComponent? kit) && kit.Stance == CasteStance.DefendWeeds)
            team.FindNestAt = TimeSpan.MaxValue;
    }

    public void StopFight(EntityUid uid, CMURunnerCombatComponent brain)
    {
        if (TryComp(uid, out CMUCasteCoordinationComponent? team))
        {
            if (team.Guarding is { } duty)
                ReleaseEscort(duty);
            if (team.Escort is { } escort)
                ReleaseEscort(escort);
            EndStrike(team);
            // It looks for another weed node close by when the next fight starts.
            team.Nest = null;
            team.Withdrawing = team.ReadyAtNest = team.Builder = team.BracedForBattery = false;
            team.RecoverySearch = null;
            team.VehicleTarget = null;
            team.Clearing = null;
        }

        // It could not walk away otherwise.
        if (_fortify.IsFortified(uid))
            _fortify.TryBreakFortify(uid);

        Stop(uid, brain);
        _packs.Leave(uid);
        brain.Paused = true;
    }

    /// <summary>Whether it still goes after someone.</summary>
    public bool HasContact(EntityUid uid, CMURunnerCombatComponent brain) =>
        brain.Target != null || CompOrNull<CMUCasteCoordinationComponent>(uid)?.VehicleTarget != null;
}
