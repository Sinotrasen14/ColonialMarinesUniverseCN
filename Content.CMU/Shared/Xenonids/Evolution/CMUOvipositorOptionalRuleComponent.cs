using Content.Shared._RMC14.Xenonids.Evolution;

namespace Content.Shared.CMU14.Xenonids.Evolution;

/// <summary>While this game rule is active, hives without a Queen on her ovipositor gain evolution points slower instead of not at all.</summary>
[RegisterComponent]
[Access(typeof(XenoEvolutionSystem))]
public sealed partial class CMUOvipositorOptionalRuleComponent : Component
{
    [DataField]
    public float Multiplier = 0.2f;

    /// <summary>Used instead while the hive has a living Shrike.</summary>
    [DataField]
    public float ShrikeMultiplier = 0.5f;
}
