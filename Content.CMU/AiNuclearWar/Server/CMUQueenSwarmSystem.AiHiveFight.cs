using Content.Server.CMU14.Xenomorphs.Lurker;
using Content.Server.CMU14.Xenomorphs.Packs;
using Content.Server.CMU14.Xenomorphs.Runner;
using Content.Server.NPC.Components;
using Content.Shared._RMC14.Marines;
using Content.Shared._RMC14.Xenonids.Devour;
using Robust.Shared.Prototypes;

namespace Content.Server.CMU14.Xenomorphs.Swarm;

/// <summary>
///     Has members of the AI hive fight the way the xenos of the cmu-xenos panel do. The swarm brings them to their
///     enemies, hands them over for the fight, and takes them back once it is over.
/// </summary>
public sealed partial class CMUQueenSwarmSystem
{
    [Dependency] private CMURunnerCombatSystem _fights = default!;

    /// <summary>It carries on with its orders this long after it lost its enemies.</summary>
    private static readonly TimeSpan SearchTime = TimeSpan.FromSeconds(4);

    /// <summary>A fight in which nobody gets hurt for this long leads nowhere, as with someone out of reach.</summary>
    private static readonly TimeSpan StallTime = TimeSpan.FromSeconds(20);

    /// <summary>After that the swarm breaks its way through for a while.</summary>
    private static readonly TimeSpan StallPause = TimeSpan.FromSeconds(8);

    /// <summary>How each caste fights, taken from the NPC made from it. Null until it is needed.</summary>
    private Dictionary<string, EntityPrototype>? _fightKits;

    public bool IsFighting(EntityUid member) => TryComp(member, out CMURunnerCombatComponent? brain) && !brain.Paused;

    /// <summary>Whether it fights, or claws at anything.</summary>
    public bool IsInCombat(EntityUid member) => HasComp<NPCMeleeCombatComponent>(member) || IsFighting(member);

    /// <summary>Whether this is someone the AI hive leaves alone, such as a captive.</summary>
    public bool IsSpared(EntityUid member, EntityUid target) =>
        HasComp<CMUSwarmAgentComponent>(member) && (HasComp<DevouredComponent>(target) || IsProtectedCapture(target));

    public bool HasFightKit(EntProtoId caste) => FightKits().ContainsKey(caste);

    private Dictionary<string, EntityPrototype> FightKits()
    {
        if (_fightKits != null)
            return _fightKits;

        _fightKits = new Dictionary<string, EntityPrototype>();
        var brain = Factory.GetComponentName<CMURunnerCombatComponent>();
        foreach (var npc in _prototypes.EnumeratePrototypes<EntityPrototype>())
        {
            if (npc.Components.ContainsKey(brain) && npc.Parents is { Length: 1 } parents)
                _fightKits.TryAdd(parents[0], npc);
        }

        return _fightKits;
    }

    private CMURunnerCombatComponent? EnsureFightKit(EntityUid member)
    {
        if (TryComp(member, out CMURunnerCombatComponent? brain))
            return brain;

        if (MetaData(member).EntityPrototype?.ID is not { } caste || !FightKits().TryGetValue(caste, out var npc))
            return null;

        var kit = new ComponentRegistry();
        // In this order, as the second adjusts the first.
        foreach (var name in new[]
                 {
                     Factory.GetComponentName<CMURunnerCombatComponent>(),
                     Factory.GetComponentName<CMUCasteCombatComponent>(),
                     Factory.GetComponentName<CMULurkerCombatComponent>(),
                 })
        {
            if (npc.Components.TryGetValue(name, out var part))
                kit[name] = part;
        }

        EntityManager.AddComponents(member, kit);
        return CompOrNull<CMURunnerCombatComponent>(member);
    }

    /// <returns>False when the swarm has to deal with this enemy itself.</returns>
    private bool TryStartFight(EntityUid member, CMUSwarmAgentComponent agent, EntityUid enemy)
    {
        // On its way to heal it only claws at who gets close, or it would never get there.
        if (!agent.AttacksAllHumans || agent.Refuge != null || agent.FightAgain > _timing.CurTime || !HasComp<MarineComponent>(enemy) ||
            EnsureFightKit(member) is not { } brain)
            return false;

        HandOver(member, agent, brain);
        _fights.StartFight(member, brain, enemy);
        return true;
    }

    private void HandOver(EntityUid member, CMUSwarmAgentComponent agent, CMURunnerCombatComponent brain)
    {
        RemComp<NPCMeleeCombatComponent>(member);
        _steering.Unregister(member);
        agent.MeltTarget = null;
        agent.SmashTarget = null;
        agent.WeaponTarget = null;
        agent.ContactAt = agent.HarmAt = _timing.CurTime;
        agent.Harm = Harm(member, brain);
    }

    /// <returns>False when it is not in a fight, or no longer.</returns>
    private bool ContinueFight(EntityUid member, CMUSwarmAgentComponent agent, CMUSwarmControllerComponent controller)
    {
        if (!TryComp(member, out CMURunnerCombatComponent? brain) || brain.Paused)
            return false;

        var now = _timing.CurTime;
        if (_fights.HasContact(member, brain))
            agent.ContactAt = now;
        else if (_packs.IsMarching(member))
            agent.ContactAt = agent.HarmAt = now;
        else if (HasComp<CMUAdminXenoComponent>(member))
        {
            // It got there without meeting anyone, or its pack gave up.
            _fights.StopFight(member, brain);
            Wake(member, agent);
            return false;
        }

        var harm = Harm(member, brain);
        if (harm != agent.Harm)
        {
            agent.Harm = harm;
            agent.HarmAt = now;
        }

        var stalled = now - agent.HarmAt > StallTime;
        if (stalled || now - agent.ContactAt > SearchTime)
        {
            _fights.StopFight(member, brain);
            Wake(member, agent);
            agent.FightAgain = stalled ? now + StallPause : TimeSpan.Zero;
            return false;
        }

        // Others that are free rather go for someone else.
        if (brain.Target is { } target)
            controller.AssignedTargets[target] = controller.AssignedTargets.GetValueOrDefault(target) + 1;
        return true;
    }

    /// <summary>Changes whenever it hurts someone or gets hurt.</summary>
    private (int, float) Harm(EntityUid member, CMURunnerCombatComponent brain) =>
        (brain.DamageEvents, _damageable.GetTotalDamage(member).Float());
}
