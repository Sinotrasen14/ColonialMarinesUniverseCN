using Content.Shared.Actions;
using Content.Shared.Damage;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared.CMU14.Eord;

/// <summary>
/// The Ultimate Hunter: can't be stunned, knocked down or slowed, and cuts down everyone around with a whirlwind.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentPause]
[Access(typeof(CMUUltimateHunterSystem))]
public sealed partial class CMUUltimateHunterComponent : Component
{
    /// <summary>Dealt to everyone in range on each turn, before their armor.</summary>
    [DataField(required: true)]
    public DamageSpecifier WhirlwindDamage = new();

    [DataField]
    public float WhirlwindRange = 2.5f;

    [DataField]
    public int WhirlwindTurns = 4;

    [DataField]
    public TimeSpan WhirlwindInterval = TimeSpan.FromSeconds(0.4);

    [DataField]
    public TimeSpan WhirlwindKnockdown = TimeSpan.FromSeconds(1);

    [DataField]
    public EntProtoId WhirlwindHitEffect = "CMEffectPunch";

    [DataField]
    public SoundSpecifier? WhirlwindSound;

    [DataField]
    public SoundSpecifier? WhirlwindHitSound;

    /// <summary>Turns still to come of the whirlwind in progress.</summary>
    [ViewVariables]
    public int TurnsLeft;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextTurn;
}

/// <summary>One of a pair of blades, which strikes faster while its twin is in the other hand.</summary>
[RegisterComponent, NetworkedComponent]
[Access(typeof(CMUUltimateHunterSystem))]
public sealed partial class CMUHunterBladeComponent : Component
{
    [DataField]
    public float PairedAttackRate = 1.5f;
}

public sealed partial class CMUHunterWhirlwindActionEvent : InstantActionEvent;
