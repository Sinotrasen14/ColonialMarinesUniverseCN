// CMU14: interaction action effects ported from the SpaceFront/Wega interaction system.
using System.Numerics;
using Content.Shared._RMC14.Stamina;
using Content.Shared.Cuffs;
using Content.Shared.Cuffs.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Popups;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Serialization;

namespace Content.Shared.CMU14.Interaction;

/// <summary>
/// Base class for effects applied by CMU interaction actions.
/// </summary>
[Serializable]
[ImplicitDataDefinitionForInheritors]
public abstract partial class CMUInteractionEffect
{
    public abstract void Apply(EntityUid user, EntityUid target, IEntityManager entityManager);
}

[Serializable, NetSerializable]
public enum CMUEffectTarget : byte
{
    User,
    Target,
    Both
}

[Serializable]
[DataDefinition]
public sealed partial class CMUPlaySoundEffect : CMUInteractionEffect
{
    [DataField(required: true)]
    public SoundSpecifier Sound { get; private set; } = default!;

    public override void Apply(EntityUid user, EntityUid target, IEntityManager entityManager)
    {
        var audioSystem = entityManager.System<SharedAudioSystem>();
        audioSystem.PlayPvs(Sound, target);
    }
}

[Serializable]
[DataDefinition]
public sealed partial class CMUPopupMessageEffect : CMUInteractionEffect
{
    [DataField]
    public LocId? UserMessage { get; private set; }

    [DataField]
    public LocId? TargetMessage { get; private set; }

    [DataField]
    public LocId? OtherMessage { get; private set; }

    [DataField]
    public Color? ColorMessage { get; private set; }

    public override void Apply(EntityUid user, EntityUid target, IEntityManager entityManager)
    {
        var popupSystem = entityManager.System<SharedPopupSystem>();

        if (!string.IsNullOrWhiteSpace(UserMessage))
        {
            var message = Loc.GetString(UserMessage,
                ("user", Identity.Name(user, entityManager, user)),
                ("target", Identity.Name(target, entityManager, user)));

            var popupType = ColorMessage == Color.Red ? PopupType.SmallCaution : PopupType.Small;
            popupSystem.PopupEntity(message, user, user, popupType);
        }

        if (!string.IsNullOrWhiteSpace(TargetMessage))
        {
            var message = Loc.GetString(TargetMessage,
                ("user", Identity.Name(user, entityManager, target)),
                ("target", Identity.Name(target, entityManager, target)));

            var popupType = ColorMessage == Color.Red ? PopupType.SmallCaution : PopupType.Small;
            popupSystem.PopupEntity(message, target, target, popupType);
        }

        if (!string.IsNullOrWhiteSpace(OtherMessage))
        {
            var filter = Filter.Pvs(target, entityManager: entityManager)
                .RemoveWhereAttachedEntity(uid => uid == user)
                .RemoveWhereAttachedEntity(uid => uid == target);

            var popupType = ColorMessage == Color.Red ? PopupType.SmallCaution : PopupType.Small;
            popupSystem.PopupEntity(
                Loc.GetString(OtherMessage,
                    ("user", Identity.Name(user, entityManager)),
                    ("target", Identity.Name(target, entityManager))),
                target,
                filter,
                false,
                popupType);
        }
    }
}

[Serializable]
[DataDefinition]
public sealed partial class CMUSendMessageEffect : CMUInteractionEffect
{
    [DataField(required: true)]
    public LocId Message { get; private set; } = default!;

    [DataField]
    public CMUEffectTarget Sender { get; private set; } = CMUEffectTarget.User;

    public override void Apply(EntityUid user, EntityUid target, IEntityManager entityManager)
    {
        var entity = Sender == CMUEffectTarget.User ? user : target;
        var popup = entityManager.System<SharedPopupSystem>();

        popup.PopupEntity(
            Loc.GetString(Message,
                ("user", Identity.Name(user, entityManager, entity)),
                ("target", Identity.Name(target, entityManager, entity))),
            entity,
            Filter.Pvs(entity, entityManager: entityManager),
            false);
    }
}

[Serializable]
[DataDefinition]
public sealed partial class CMUSpawnEntitiesEffect : CMUInteractionEffect
{
    [DataField(required: true)]
    public List<EntProtoId> SpawnEntities { get; private set; } = new();

    [DataField]
    public float Offset { get; private set; }

    [DataField]
    public bool TryPickup { get; private set; }

    [DataField]
    public bool ThrowEntities { get; private set; }

    public override void Apply(EntityUid user, EntityUid target, IEntityManager entityManager)
    {
        var random = IoCManager.Resolve<IRobustRandom>();
        var handsSystem = entityManager.System<SharedHandsSystem>();
        var throwingSystem = entityManager.System<ThrowingSystem>();
        var transformSystem = entityManager.System<SharedTransformSystem>();

        var position = transformSystem.GetMapCoordinates(target);

        foreach (var ent in SpawnEntities)
        {
            var finalPosition = position;
            finalPosition.Offset(new Vector2(
                random.NextFloat(-Offset, Offset),
                random.NextFloat(-Offset, Offset)));

            var spawned = entityManager.SpawnEntity(ent, finalPosition);
            if (TryPickup)
                handsSystem.TryPickupAnyHand(user, spawned);
            else if (ThrowEntities)
                throwingSystem.TryThrow(spawned, random.NextVector2());
        }
    }
}

[Serializable]
[DataDefinition]
public sealed partial class CMUStaminaDamageEffect : CMUInteractionEffect
{
    [DataField(required: true)]
    public float Amount { get; private set; }

    public override void Apply(EntityUid user, EntityUid target, IEntityManager entityManager)
    {
        // CMU14: RMC humanoids use RMCStamina rather than the base Stamina component.
        if (entityManager.TryGetComponent<RMCStaminaComponent>(target, out var rmcStamina))
        {
            var rmcStaminaSystem = entityManager.System<RMCStaminaSystem>();
            rmcStaminaSystem.DoStaminaDamage((target, rmcStamina), Amount);
            return;
        }

        var staminaSystem = entityManager.System<SharedStaminaSystem>();
        staminaSystem.TryTakeStamina(target, Amount);
    }
}

[Serializable]
[DataDefinition]
public sealed partial class CMUKnockdownEffect : CMUInteractionEffect
{
    public override void Apply(EntityUid user, EntityUid target, IEntityManager entityManager)
    {
        var stunSystem = entityManager.System<SharedStunSystem>();
        stunSystem.TryKnockdown(target, TimeSpan.FromSeconds(2), false);
    }
}

[Serializable]
[DataDefinition]
public sealed partial class CMUProbEffect : CMUInteractionEffect
{
    [DataField("prob", required: true)]
    public float Probability { get; private set; } = 1f;

    [DataField(required: true)]
    public List<CMUInteractionEffect> Effects { get; private set; } = new();

    [DataField("target")]
    public CMUEffectTarget EffectTarget { get; private set; } = CMUEffectTarget.Target;

    [DataField]
    public bool RollEach { get; private set; }

    [DataField]
    public List<CMUInteractionEffect>? FailEffects { get; private set; }

    public override void Apply(EntityUid user, EntityUid target, IEntityManager entityManager)
    {
        var random = IoCManager.Resolve<IRobustRandom>();
        var effectTargets = GetEffectTargets(user, target, EffectTarget);

        if (RollEach)
        {
            foreach (var effect in Effects)
            {
                if (random.Prob(Probability))
                    ApplyEffectToTargets(effect, user, effectTargets, entityManager);
                else if (FailEffects != null)
                {
                    foreach (var failEffect in FailEffects)
                        ApplyEffectToTargets(failEffect, user, effectTargets, entityManager);
                }
            }

            return;
        }

        if (random.Prob(Probability))
        {
            foreach (var effect in Effects)
                ApplyEffectToTargets(effect, user, effectTargets, entityManager);
        }
        else if (FailEffects != null)
        {
            foreach (var failEffect in FailEffects)
                ApplyEffectToTargets(failEffect, user, effectTargets, entityManager);
        }
    }

    private static List<EntityUid> GetEffectTargets(EntityUid user, EntityUid target, CMUEffectTarget effectTarget)
    {
        var targets = new List<EntityUid>();

        switch (effectTarget)
        {
            case CMUEffectTarget.User:
                targets.Add(user);
                break;
            case CMUEffectTarget.Target:
                targets.Add(target);
                break;
            case CMUEffectTarget.Both:
                targets.Add(user);
                targets.Add(target);
                break;
        }

        return targets;
    }

    private static void ApplyEffectToTargets(
        CMUInteractionEffect effect,
        EntityUid user,
        List<EntityUid> targets,
        IEntityManager entityManager)
    {
        foreach (var effectTarget in targets)
            effect.Apply(user, effectTarget, entityManager);
    }
}

[Serializable]
[DataDefinition]
public sealed partial class CMUShacklingEffect : CMUInteractionEffect
{
    public override void Apply(EntityUid user, EntityUid target, IEntityManager entityManager)
    {
        if (!entityManager.TryGetComponent<CuffableComponent>(target, out var cuffable))
            return;

        var cuffableSystem = entityManager.System<SharedCuffableSystem>();
        if (cuffableSystem.IsCuffed((target, cuffable)))
            return;

        var handsSystem = entityManager.System<SharedHandsSystem>();
        if (!handsSystem.TryGetActiveItem(user, out var item))
            return;

        cuffableSystem.TryCuffing(user, target, item.Value);
    }
}

[Serializable]
[DataDefinition]
public sealed partial class CMUDamageEffect : CMUInteractionEffect
{
    [DataField("damage", required: true)]
    public DamageSpecifier TargetDamage { get; private set; } = default!;

    [DataField]
    public bool IgnoreResistances { get; private set; }

    public override void Apply(EntityUid user, EntityUid target, IEntityManager entityManager)
    {
        var damageSystem = entityManager.System<DamageableSystem>();
        damageSystem.TryChangeDamage(target, TargetDamage, IgnoreResistances, origin: user);
    }
}
