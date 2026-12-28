using Content.Shared._RMC14.Xenonids.Strain;
using Content.Shared.Actions.Components;
using Content.Shared.CMU14.Xenonids.Strain;
using Content.Shared.Popups;
using Content.Shared.Prototypes;

namespace Content.Shared._RMC14.Xenonids.Evolution;

public sealed partial class XenoEvolutionSystem
{
    private void OnDestrainMapInit(Entity<XenoStrainComponent> ent, ref MapInitEvent args)
    {
        if (_net.IsClient || ent.Comp.BaseCaste is not { } baseCaste || HasComp<XenoEvolutionComponent>(ent))
            return;

        // Some strains do not evolve further, but still need the menu and a place to keep their points.
        var evolution = AddComp<XenoEvolutionComponent>(ent);
        if (_prototypes.TryIndex(baseCaste, out var prototype) &&
            prototype.TryComp(out XenoEvolutionComponent? baseEvolution, _compFactory))
        {
            evolution.Max = baseEvolution.Max;
        }

        evolution.PointsPerSecond = 0;
        evolution.EarlyPointsPerSecond = 0;
        Dirty(ent, evolution);
    }

    private bool DestrainCooldownCheckPopup(EntityUid xeno)
    {
        if (!TryComp(xeno, out CMUXenoDestrainCooldownComponent? cooldown) ||
            cooldown.NextDestrainAt <= _timing.CurTime)
        {
            return true;
        }

        var seconds = (int)Math.Ceiling((cooldown.NextDestrainAt - _timing.CurTime).TotalSeconds);
        _popup.PopupEntity(Loc.GetString("cmu-xeno-destrain-cooldown",
            ("minutes", seconds / 60), ("seconds", seconds % 60)), xeno, xeno, PopupType.MediumCaution);
        return false;
    }

    private void TransferStrainCombatState(EntityUid oldXeno, EntityUid newXeno)
    {
        var damage = _damageable.GetAllDamage(oldXeno);
        if (damage.GetTotal() > 0)
        {
            // A strain may have a different health pool. Keep the injury fraction and damage types.
            if (_mobThresholds.TryGetIncapThreshold(oldXeno, out var before) && before.Value > 0 &&
                _mobThresholds.TryGetIncapThreshold(newXeno, out var after) && after.Value > 0)
                damage *= after.Value.Float() / before.Value.Float();

            _damageable.SetDamage(newXeno, damage);
        }

        var cooldowns = new Dictionary<string, ActionCooldown>();
        foreach (var action in _action.GetActions(oldXeno))
        {
            if (action.Comp.Cooldown is { } cooldown && cooldown.End > _timing.CurTime &&
                Prototype(action.Owner) is { } proto)
                cooldowns[proto.ID] = cooldown;
        }

        foreach (var action in _action.GetActions(newXeno))
        {
            if (Prototype(action.Owner) is { } proto && cooldowns.TryGetValue(proto.ID, out var previous) &&
                (action.Comp.Cooldown is not { } current || current.End < previous.End))
                _action.SetCooldown((action.Owner, action.Comp), previous.Start, previous.End);
        }
    }

    private void StartDestrainCooldown(EntityUid xeno)
    {
        var cooldown = EnsureComp<CMUXenoDestrainCooldownComponent>(xeno);
        cooldown.NextDestrainAt = _timing.CurTime + cooldown.Cooldown;
    }

    private void TransferDestrainCooldown(EntityUid oldXeno, EntityUid newXeno)
    {
        if (!TryComp(oldXeno, out CMUXenoDestrainCooldownComponent? oldCooldown))
            return;

        var newCooldown = EnsureComp<CMUXenoDestrainCooldownComponent>(newXeno);
        newCooldown.Cooldown = oldCooldown.Cooldown;
        newCooldown.NextDestrainAt = oldCooldown.NextDestrainAt;
    }
}
