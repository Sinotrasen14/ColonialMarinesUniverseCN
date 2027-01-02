using Content.Shared._RMC14.Gibbing;
using Content.Shared.Mobs;
using Content.Shared.Movement.Pulling.Components;
using Robust.Shared.Containers;

namespace Content.Server.CMU14.AiNuclearWar;

/// <summary>A xeno of the AI hive, whose body does not stay for long.</summary>
[RegisterComponent]
public sealed partial class CMUAiXenoComponent : Component
{
    /// <summary>When its body goes away. Null while it lives.</summary>
    public TimeSpan? GoneAt;
}

/// <summary>Keeps the bodies of an endless hive from piling up.</summary>
public sealed partial class CMUAiHiveRuleSystem
{
    [Dependency] private SharedContainerSystem _corpseContainers = default!;

    /// <summary>Castes that burst more often than this still do.</summary>
    public const float CorpseGibChance = 0.5f;

    public static readonly TimeSpan CorpseTime = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan CorpseCheck = TimeSpan.FromSeconds(5);

    private TimeSpan _nextCorpseCheck;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<CMUAiXenoComponent, MobStateChangedEvent>(OnAiXenoState);
    }

    public void MarkAiXeno(EntityUid xeno)
    {
        EnsureComp<CMUAiXenoComponent>(xeno);
        var gib = EnsureComp<RMCGibOnDeathComponent>(xeno);
        gib.GibChance = MathF.Max(gib.GibChance, CorpseGibChance);
        // With so little health nearly every shot is far more than it takes.
        gib.DamageGibMultiplier = 0;
        Dirty(xeno, gib);
    }

    private void OnAiXenoState(Entity<CMUAiXenoComponent> xeno, ref MobStateChangedEvent args)
    {
        xeno.Comp.GoneAt = args.NewMobState == MobState.Dead ? Timing.CurTime + CorpseTime : null;
        if (args.NewMobState == MobState.Dead)
            _swarm.NoteDeath(xeno);
    }

    private void UpdateCorpses()
    {
        if (Timing.CurTime < _nextCorpseCheck)
            return;

        _nextCorpseCheck = Timing.CurTime + CorpseCheck;
        var query = EntityQueryEnumerator<CMUAiXenoComponent>();
        while (query.MoveNext(out var uid, out var xeno))
        {
            // Someone may be taking it somewhere.
            if (xeno.GoneAt is { } gone && gone <= Timing.CurTime && !_corpseContainers.IsEntityInContainer(uid) &&
                !(TryComp(uid, out PullableComponent? pullable) && pullable.BeingPulled))
                QueueDel(uid);
        }
    }
}
