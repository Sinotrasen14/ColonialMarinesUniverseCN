using Content.Shared._RMC14.Xenonids.Hive;
using Robust.Shared.Prototypes;

namespace Content.Server.CMU14.AiNuclearWar;

/// <summary>AI xenos an admin spawned by command. They hunt the nearest human on any map, without the rule.</summary>
public sealed partial class CMUAiHiveRuleSystem
{
    private const float TestHealth = 0.3f;

    private readonly List<EntityUid> _testXenos = new();
    private TimeSpan _nextTestAbilities;
    private TimeSpan _nextTestOrders;

    public int SpawnTestXenos(EntityUid admin, EntProtoId caste, int count)
    {
        if (!HasComp<HiveComponent>(_distress.TheHive))
            return 0;

        // On the ground where the admin is, not attached to the admin.
        var home = Spawn(null, _xforms.GetMoverCoordinates(admin));
        var spawned = 0;
        for (; spawned < count; spawned++)
        {
            if (_swarm.SpawnMember(_distress.TheHive, home, caste) is not { } xeno)
                break;

            _swarm.AttackAllHumans(xeno);
            ScaleHealth(xeno, TestHealth);
            _testXenos.Add(xeno);
        }

        return spawned;
    }

    public int ClearTestXenos()
    {
        var cleared = 0;
        foreach (var xeno in _testXenos)
        {
            if (TerminatingOrDeleted(xeno))
                continue;

            QueueDel(xeno);
            cleared++;
        }

        _testXenos.Clear();
        return cleared;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_testXenos.Count == 0 || Timing.CurTime < _nextTestAbilities)
            return;

        _nextTestAbilities = Timing.CurTime + TimeSpan.FromSeconds(0.5);
        // Dead ones stay listed, so clearing removes the bodies too.
        _testXenos.RemoveAll(xeno => TerminatingOrDeleted(xeno));
        var order = Timing.CurTime >= _nextTestOrders;
        if (order)
            _nextTestOrders = Timing.CurTime + TimeSpan.FromSeconds(3);

        var humans = order ? Prey(planetOnly: false) : new List<EntityUid>();
        foreach (var xeno in _testXenos)
        {
            if (!_mobState.IsAlive(xeno))
                continue;

            _swarm.UseAbility(xeno);
            if (!order)
                continue;

            var map = Transform(xeno).MapUid;
            if (Nearest(xeno, humans.FindAll(human => Transform(human).MapUid == map)) is { } target)
                _swarm.HuntOnly(xeno, target);
            else
                _swarm.EndHunt(xeno);
        }
    }
}
