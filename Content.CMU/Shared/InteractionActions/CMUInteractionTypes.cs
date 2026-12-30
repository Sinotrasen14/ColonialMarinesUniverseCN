// CMU14: interaction action data types ported from the SpaceFront/Wega interaction system.
using Content.Shared.DoAfter;
using Content.Shared.Verbs;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom.Prototype.Array;
using Robust.Shared.Utility;

namespace Content.Shared.CMU14.Interaction;

public static class CMUVerbCategory
{
    public static readonly VerbCategory Interaction = new("cmu-verb-categories-interaction", null);
}

[Prototype("cmuInteractionAction")]
public sealed partial class CMUInteractionActionPrototype : IPrototype, IInheritingPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [ParentDataField(typeof(AbstractPrototypeIdArraySerializer<CMUInteractionActionPrototype>))]
    public string[]? Parents { get; private set; }

    [AbstractDataField]
    [NeverPushInheritance]
    public bool Abstract { get; private set; }

    [DataField]
    [AlwaysPushInheritance]
    public LocId Name { get; private set; } = default!;

    [DataField]
    [AlwaysPushInheritance]
    public SpriteSpecifier? Icon { get; private set; }

    [DataField]
    [AlwaysPushInheritance]
    public bool CanInteractSelf { get; private set; }

    [DataField]
    [AlwaysPushInheritance]
    public bool OnlyInteractSelf { get; private set; }

    [DataField]
    [AlwaysPushInheritance]
    public int Priority { get; private set; }

    [DataField]
    [AlwaysPushInheritance]
    public float Cooldown { get; private set; }

    [DataField]
    [AlwaysPushInheritance]
    public float Delay { get; private set; }

    [DataField]
    [AlwaysPushInheritance]
    public LocId? DelayStartUserMessage { get; private set; }

    [DataField]
    [AlwaysPushInheritance]
    public LocId? DelayStartTargetMessage { get; private set; }

    [DataField]
    [AlwaysPushInheritance]
    public LocId? DelayStartOtherMessage { get; private set; }

    [DataField]
    [AlwaysPushInheritance]
    public Color? DelayStartColorMessage { get; private set; }

    [DataField]
    [AlwaysPushInheritance]
    public List<CMUInteractionCondition> Conditions { get; private set; } = new();

    [DataField]
    [AlwaysPushInheritance]
    public List<CMUInteractionEffect> Effects { get; private set; } = new();
}

// Deliberately not networked: verbs and cooldowns are server-authoritative and sent through
// the regular server verb request path.
[RegisterComponent]
public sealed partial class CMUInteractionActionsComponent : Component
{
    [DataField]
    public Dictionary<ProtoId<CMUInteractionActionPrototype>, TimeSpan> Cooldowns = new();
}

[Serializable, NetSerializable]
public sealed partial class CMUInteractionDoAfterEvent : SimpleDoAfterEvent
{
    [DataField]
    public ProtoId<CMUInteractionActionPrototype> ActionId = default;

    public CMUInteractionDoAfterEvent()
    {
    }

    public CMUInteractionDoAfterEvent(ProtoId<CMUInteractionActionPrototype> actionId)
    {
        ActionId = actionId;
    }
}
