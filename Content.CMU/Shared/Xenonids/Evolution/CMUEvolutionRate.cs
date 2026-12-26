using Content.Shared.FixedPoint;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared.CMU14.Xenonids.Evolution;

/// <summary>What a xeno gains in evolution points each second, and why.</summary>
[Serializable, NetSerializable]
public sealed class CMUEvolutionRate
{
    public FixedPoint2 PerSecond;

    /// <summary>The same before <see cref="Multiplier"/>. Points above the maximum drain this fast.</summary>
    public FixedPoint2 BeforeMultiplier;

    /// <summary>The caste's own gain, or the hijack surge's when that replaces everything else.</summary>
    public FixedPoint2 Base;

    public CMUEvolutionBase BaseKind;

    /// <summary>Bonuses from the hive, one entry per kind of source.</summary>
    public List<CMUEvolutionSource> Sources = new();

    /// <summary>The hive needs an ovipositor it does not have. Points then come at <see cref="Multiplier"/>, which may be zero.</summary>
    public bool LackingOvipositor;

    public float Multiplier = 1;

    /// <summary>A living Shrike softens the lack of an ovipositor.</summary>
    public bool Shrike;

    /// <summary>The points are full and no longer rise.</summary>
    public bool Full;
}

[Serializable, NetSerializable]
public enum CMUEvolutionBase : byte
{
    Normal,
    Early,
    Surge,
}

[Serializable, NetSerializable]
public record struct CMUEvolutionSource(EntProtoId Source, int Count, FixedPoint2 Amount);
