using System.Linq;
using Content.Server.CMU14.Threats.Mobs.SubvertedSynth;
using Content.Server.EUI;
using Content.Server.Ghost;
using Content.Shared.Atmos.Rotting;
using Content.Shared.CMU14.Threats.Mobs.SubvertedSynth;
using Content.Shared.CMU14.Weapons.Taser;
using Content.Shared.CMU14.Yautja;
using Content.Shared.Damage;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Throwing;
using Content.Shared.Traits.Assorted;
using Content.Shared._RMC14.Damage;
using Content.Shared._RMC14.Medical.Defibrillator;
using Content.Shared._RMC14.Stamina;
using Content.Shared._RMC14.Stun;
using Content.Shared._RMC14.Synth;
using Content.Shared._RMC14.Xenonids;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Timer = Robust.Shared.Timing.Timer;

namespace Content.Server.CMU14.Weather;

// What a strike does to whoever it hits.
public sealed partial class CMULightningSystem
{
    [Dependency] private CMUTetherTaserSystem _taser = default!;
    [Dependency] private EuiManager _eui = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private ISharedPlayerManager _player = default!;
    [Dependency] private MobThresholdSystem _mobThreshold = default!;
    [Dependency] private RMCDefibrillatorSystem _defibrillator = default!;
    [Dependency] private RMCSizeStunSystem _sizeStun = default!;
    [Dependency] private RMCStaminaSystem _stamina = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedRMCDamageableSystem _rmcDamageable = default!;
    [Dependency] private SharedRottingSystem _rotting = default!;
    [Dependency] private SubvertedSynthRuleSystem _subversion = default!;
    [Dependency] private ThrowingSystem _throwing = default!;

    private const float ThrowSpeed = 5;

    /// <summary>
    ///     The fire on whoever was just revived goes out after this long. They are often out cold and cannot roll it out.
    /// </summary>
    private static readonly TimeSpan RevivedBurnTime = TimeSpan.FromSeconds(5);

    /// <summary>
    ///     Damage left for that fire to do without killing them again.
    /// </summary>
    private const float BurnRoom = 6;

    private void StrikeMob(Entity<CMULightningStrikeComponent> ent, Entity<MobStateComponent> mob)
    {
        if (_mobState.IsDead(mob, mob) && TryDefibrillate(ent, mob))
        {
            HurtRevived(ent, mob);
            BurnAndShock(ent, mob);
            Timer.Spawn(RevivedBurnTime, () =>
            {
                if (!TerminatingOrDeleted(mob))
                    _flammable.Extinguish(mob.Owner);
            });
            return;
        }

        // First, because whoever collapses drops everything at their feet.
        ThrowHeldItems(mob, ent.Comp.ThrowDistance);

        _damageable.TryChangeDamage(mob.Owner, ent.Comp.Damage, origin: ent);
        if (TerminatingOrDeleted(mob))
            return;

        BurnAndShock(ent, mob);
        if (_mobState.IsDead(mob, mob))
            return;

        if (TryComp(mob, out RMCStaminaComponent? stamina))
            _stamina.DoStaminaDamage((mob, stamina), stamina.Max);
        else
            _sizeStun.TryKnockOut(mob, ent.Comp.KnockOut);

        if (HasComp<SynthComponent>(mob) &&
            TryComp(ent, out SynthSubverterComponent? subverter) &&
            _random.Prob(Math.Clamp(ent.Comp.RogueSynthChance, 0, 1)))
        {
            _subversion.TrySubvert(mob, subverter);
        }
    }

    private void BurnAndShock(Entity<CMULightningStrikeComponent> ent, EntityUid mob)
    {
        _flammable.Ignite(mob, ent.Comp.IgniteIntensity, ent.Comp.IgniteDuration, ent.Comp.IgniteDuration);
        _taser.Shock(mob, ent.Comp.Taser, ent.Comp.ShockDuration);
    }

    private void ThrowHeldItems(EntityUid mob, float distance)
    {
        foreach (var item in _hands.EnumerateHeld(mob).ToList())
        {
            // A wielded weapon also fills the other hand with a stand-in. A sling may catch what they drop.
            if (HasComp<VirtualItemComponent>(item) ||
                !_hands.TryDrop(mob, item, checkActionBlocker: false) ||
                TerminatingOrDeleted(item) ||
                _container.IsEntityInContainer(item))
            {
                continue;
            }

            _throwing.TryThrow(item, _random.NextAngle().ToVec() * distance, ThrowSpeed, compensateFriction: true);
        }
    }

    /// <summary>
    ///     Revives the dead like a charged defibrillator, but armor and being a synthetic do not stop it.
    ///     False if it could not.
    /// </summary>
    private bool TryDefibrillate(Entity<CMULightningStrikeComponent> ent, EntityUid target)
    {
        if (!CanDefibrillate(target) || !ent.Comp.Defibrillator.TryGet(out var defibrillator, _prototypes, Factory))
            return false;

        var attempt = _defibrillator.PrepareRevival(target);
        if (attempt.Cancelled)
            return false;

        var heal = new DamageSpecifier(defibrillator.ZapHeal);
        if (defibrillator.RMCZapDamage != null)
        {
            foreach (var (group, amount) in defibrillator.RMCZapDamage)
            {
                heal = _rmcDamageable.DistributeDamageCached(target, group, amount, heal);
            }
        }

        if (!_defibrillator.TryRevive(target, attempt, heal, ent))
            return false;

        _popup.PopupEntity(Loc.GetString("cmu-lightning-revived", ("target", Identity.Entity(target, EntityManager))), target, PopupType.Medium);

        // Ask a ghost to come back, as a defibrillator does.
        if (_mind.TryGetMind(target, out _, out var mind) &&
            mind.CurrentEntity != target &&
            _player.TryGetSessionById(mind.UserId, out var session))
        {
            _eui.OpenEui(new ReturnToBodyEui(mind, _mind, _player), session);
        }

        return true;
    }

    private bool CanDefibrillate(EntityUid target)
    {
        return !HasComp<XenoComponent>(target) &&
               !HasComp<YautjaComponent>(target) &&
               !HasComp<UnrevivableComponent>(target) &&
               !HasComp<RMCDefibrillatorBlockedComponent>(target) &&
               !_rotting.IsRotten(target);
    }

    /// <summary>
    ///     Whoever was just revived takes the strike's damage too, or as much of it as they can survive.
    /// </summary>
    private void HurtRevived(Entity<CMULightningStrikeComponent> ent, EntityUid target)
    {
        var damage = ent.Comp.Damage;
        if (_mobThreshold.TryGetThresholdForState(target, MobState.Dead, out var dead))
        {
            var room = (dead.Value - _damageable.GetTotalDamage(target)).Float() - BurnRoom;
            var total = damage.GetTotal().Float();
            if (total > room)
                damage *= MathF.Max(room, 0) / total;
        }

        _damageable.TryChangeDamage(target, damage, origin: ent);
    }
}
