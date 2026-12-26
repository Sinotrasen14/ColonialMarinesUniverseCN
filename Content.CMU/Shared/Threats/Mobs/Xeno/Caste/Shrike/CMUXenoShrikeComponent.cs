using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared.CMU14.Threats.Mobs.Xeno.Caste.Shrike;

/// <summary>The Shrike's psychic abilities, from TGMC. Costs and cooldowns are on the actions.</summary>
[RegisterComponent, NetworkedComponent]
[Access(typeof(CMUXenoShrikeSystem))]
public sealed partial class CMUXenoShrikeComponent : Component
{
    /// <summary>How long after a Shrike dies before its hive can have another.</summary>
    [DataField]
    public TimeSpan RespawnCooldown = TimeSpan.FromMinutes(3);

    [DataField]
    public float FlingDistance = 3;

    [DataField]
    public TimeSpan FlingParalyze = TimeSpan.FromSeconds(1);

    /// <summary>How far ahead of the Shrike Unrelenting Force reaches.</summary>
    [DataField]
    public float ForceLength = 3.5f;

    /// <summary>How far to each side it reaches.</summary>
    [DataField]
    public float ForceHalfWidth = 1.5f;

    [DataField]
    public float ForceDistance = 4;

    [DataField]
    public TimeSpan ForceParalyze = TimeSpan.FromSeconds(1.5);

    /// <summary>What is left of the lifetime of a fire caught in it.</summary>
    [DataField]
    public float ForceFireMultiplier = 0.5f;

    [DataField]
    public float ThrowSpeed = 10;

    /// <summary>The share of the target's health up to critical that Psychic Cure restores.</summary>
    [DataField]
    public float CurePercentage = 0.25f;

    [DataField]
    public EntProtoId CureEffect = "RMCEffectHealQueen";

    [DataField]
    public SoundSpecifier PsychicSound = new SoundPathSpecifier("/Audio/CMU14/Xeno/Warlock/magic.ogg");

    [DataField]
    public SoundSpecifier ForceSound = new SoundPathSpecifier("/Audio/CMU14/Xeno/Warlock/roar_warlock.ogg");
}
