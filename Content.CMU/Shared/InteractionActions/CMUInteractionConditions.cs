// CMU14: interaction action conditions ported from the SpaceFront/Wega interaction system.
using Content.Shared.Cuffs;
using Content.Shared.Cuffs.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Standing;
using Content.Shared.Whitelist;
using Robust.Shared.Serialization;

namespace Content.Shared.CMU14.Interaction;

/// <summary>
/// Base class for conditions used by CMU interaction actions.
/// </summary>
[Serializable]
[ImplicitDataDefinitionForInheritors]
public abstract partial class CMUInteractionCondition
{
    [DataField]
    public bool Invert { get; private set; }

    public bool CheckWithInvert(EntityUid user, EntityUid target, IEntityManager entityManager)
    {
        var result = Check(user, target, entityManager);
        return Invert ? !result : result;
    }

    public abstract bool Check(EntityUid user, EntityUid target, IEntityManager entityManager);
}

[Serializable, NetSerializable]
public enum CMUConditionTarget : byte
{
    User,
    Target
}

[Serializable]
[DataDefinition]
public sealed partial class CMUDistanceCondition : CMUInteractionCondition
{
    [DataField]
    public float MaxRange { get; private set; } = 2f;

    public override bool Check(EntityUid user, EntityUid target, IEntityManager entityManager)
    {
        var xform = entityManager.GetComponent<TransformComponent>(user);
        var targetXform = entityManager.GetComponent<TransformComponent>(target);

        var distance = (xform.Coordinates.Position - targetXform.Coordinates.Position).Length();
        return distance <= MaxRange;
    }
}

[Serializable]
[DataDefinition]
public sealed partial class CMUMobStateCondition : CMUInteractionCondition
{
    [DataField("state", required: true)]
    public MobState TargetState { get; private set; } = MobState.Alive;

    [DataField]
    public CMUConditionTarget Target { get; private set; } = CMUConditionTarget.Target;

    public override bool Check(EntityUid user, EntityUid target, IEntityManager entityManager)
    {
        var checkEntity = Target == CMUConditionTarget.User ? user : target;
        if (!entityManager.TryGetComponent<MobStateComponent>(checkEntity, out var mobState))
            return false;

        return mobState.CurrentState == TargetState;
    }
}

[Serializable]
[DataDefinition]
public sealed partial class CMUKnockdownCondition : CMUInteractionCondition
{
    public override bool Check(EntityUid user, EntityUid target, IEntityManager entityManager)
    {
        return entityManager.TryGetComponent<StandingStateComponent>(target, out var standing) && !standing.Standing;
    }
}

[Serializable]
[DataDefinition]
public sealed partial class CMUCuffedCondition : CMUInteractionCondition
{
    public override bool Check(EntityUid user, EntityUid target, IEntityManager entityManager)
    {
        if (!entityManager.TryGetComponent<CuffableComponent>(target, out var cuffable))
            return false;

        var cuffableSystem = entityManager.System<SharedCuffableSystem>();
        return cuffableSystem.IsCuffed((target, cuffable));
    }
}

[Serializable]
[DataDefinition]
public sealed partial class CMUHasItemInHandCondition : CMUInteractionCondition
{
    [DataField]
    public EntityWhitelist? Whitelist { get; private set; }

    [DataField]
    public CMUConditionTarget Target { get; private set; } = CMUConditionTarget.User;

    public override bool Check(EntityUid user, EntityUid target, IEntityManager entityManager)
    {
        var checkEntity = Target == CMUConditionTarget.User ? user : target;

        var handsSystem = entityManager.System<SharedHandsSystem>();
        if (!handsSystem.TryGetActiveItem(checkEntity, out var item))
            return false;

        if (Whitelist == null)
            return true;

        var whitelistSystem = entityManager.System<EntityWhitelistSystem>();
        return whitelistSystem.IsWhitelistPass(Whitelist, item.Value);
    }
}
