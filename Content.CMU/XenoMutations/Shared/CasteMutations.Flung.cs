using Content.Shared._RMC14.Xenonids;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared.Damage.Systems;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Melee;
using Robust.Shared.Physics.Components;

namespace Content.Shared.CMU14.XenoMutations;

/// <summary>Someone an ability with a mutation threw, until they land. Only the server has it.</summary>
[RegisterComponent]
[Access(typeof(CMUMutationFlungSystem))]
public sealed partial class CMUMutationFlungComponent : Component
{
    public EntityUid Source;

    public float SlashMultiplier;

    public TimeSpan Paralyze;

    /// <summary>Whether the one thrown is not hurt by hitting a mob, only by hitting an obstacle.</summary>
    public bool OnlyObstacles;

    public bool Spent;

    public readonly HashSet<EntityUid> Hit = new();
}

/// <summary>What happens when someone thrown by a mutated ability hits something.</summary>
public sealed partial class CMUMutationFlungSystem : EntitySystem
{
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private SharedXenoHiveSystem _hive = default!;
    [Dependency] private SharedMeleeWeaponSystem _melee = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private XenoSystem _xeno = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<CMUMutationFlungComponent, ThrowDoHitEvent>(OnHit);
        SubscribeLocalEvent<CMUMutationFlungComponent, StopThrowEvent>(OnStop);
    }

    /// <summary>Call on the server, after the throw has started.</summary>
    public void Mark(EntityUid target, EntityUid source, float slashMultiplier, TimeSpan paralyze, bool onlyObstacles = false)
    {
        if (!HasComp<ThrownItemComponent>(target))
            return;

        var flung = EnsureComp<CMUMutationFlungComponent>(target);
        flung.Source = source;
        flung.SlashMultiplier = slashMultiplier;
        flung.Paralyze = paralyze;
        flung.OnlyObstacles = onlyObstacles;
        flung.Spent = false;
        flung.Hit.Clear();
    }

    /// <summary>Marks a target the xeno has just thrown if it has the Wall Bang mutation.</summary>
    public void TryWallBang(EntityUid xeno, EntityUid target)
    {
        if (TryComp(xeno, out CMUMutationWallBangComponent? bang))
            Mark(target, xeno, bang.SlashMultiplier, TimeSpan.Zero, true);
    }

    public void Slash(EntityUid xeno, EntityUid target, float multiplier)
    {
        var damage = _xeno.TryApplyXenoSlashDamageMultiplier(target, _melee.GetDamage(xeno, xeno) * multiplier);
        _damageable.TryChangeDamage(target, damage, origin: xeno, tool: xeno);
    }

    private void OnHit(Entity<CMUMutationFlungComponent> ent, ref ThrowDoHitEvent args)
    {
        var source = ent.Comp.Source;
        var other = args.Target;
        if (ent.Comp.Spent || other == source || TerminatingOrDeleted(source) ||
            !TryComp(other, out PhysicsComponent? physics) || !physics.Hard || !physics.CanCollide || !ent.Comp.Hit.Add(other))
            return;

        var mob = HasComp<MobStateComponent>(other);
        var enemy = mob && !_mobState.IsDead(other) && _xeno.CanAbilityAttackTarget(source, other);

        // A thrown hivemate hurts everyone it goes through and is not hurt itself.
        if (_hive.FromSameHive(source, ent.Owner))
        {
            if (enemy)
                Hurt(ent, other);
            return;
        }

        if (mob && (ent.Comp.OnlyObstacles || !enemy))
            return;

        ent.Comp.Spent = true;
        Hurt(ent, ent);
        if (enemy)
            Hurt(ent, other);
    }

    private void Hurt(Entity<CMUMutationFlungComponent> ent, EntityUid target)
    {
        Slash(ent.Comp.Source, target, ent.Comp.SlashMultiplier);
        if (ent.Comp.Paralyze > TimeSpan.Zero)
            _stun.TryParalyze(target, _xeno.TryApplyXenoDebuffMultiplier(target, ent.Comp.Paralyze), true);
    }

    private void OnStop(Entity<CMUMutationFlungComponent> ent, ref StopThrowEvent args)
    {
        // Hitting an obstacle can start another throw at once, which ends the first one.
        RemCompDeferred<CMUMutationFlungComponent>(ent);
    }
}
