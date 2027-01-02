using Content.Shared.CMU14.Particles;
using Content.Shared.CMU14.Threats.Mobs.SubvertedSynth;
using Content.Shared.CMU14.Weapons.Taser;
using Content.Shared.Damage;
using Content.Shared.Medical;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server.CMU14.Weather;

/// <summary>
///     Lightning about to hit this spot. Sparks crackle over it for <see cref="Delay"/>, then the bolt lands.
/// </summary>
[RegisterComponent, Access(typeof(CMULightningSystem))]
public sealed partial class CMULightningStrikeComponent : Component
{
    [DataField]
    public TimeSpan Delay = TimeSpan.FromSeconds(2);

    /// <summary>
    ///     How far <see cref="Damage"/> reaches.
    /// </summary>
    [DataField]
    public float Radius = 1.5f;

    [DataField]
    public DamageSpecifier Damage = new();

    /// <summary>
    ///     Whoever it hits convulses like someone held at the end of this taser.
    /// </summary>
    [DataField]
    public EntProtoId<CMUTetherTaserComponent> Taser = "RMCWeaponTaser";

    [DataField]
    public TimeSpan ShockDuration = TimeSpan.FromSeconds(4);

    /// <summary>
    ///     How many tiles away the things they held land.
    /// </summary>
    [DataField]
    public float ThrowDistance = 1;

    /// <summary>
    ///     How long it knocks out a mob that has no stamina to drain.
    /// </summary>
    [DataField]
    public TimeSpan KnockOut = TimeSpan.FromSeconds(4);

    /// <summary>
    ///     How strongly it sets whoever it hits on fire.
    /// </summary>
    [DataField]
    public int IgniteIntensity = 2;

    [DataField]
    public int IgniteDuration = 1;

    /// <summary>
    ///     Chance to turn a synthetic rogue. The strike's <see cref="SynthSubverterComponent"/> says how.
    /// </summary>
    [DataField]
    public float RogueSynthChance = 0.05f;

    /// <summary>
    ///     A strike heals and revives the dead like this defibrillator would.
    /// </summary>
    [DataField]
    public EntProtoId<DefibrillatorComponent> Defibrillator = "CMDefibrillator";

    /// <summary>
    ///     A short-lived light where the bolt lands.
    /// </summary>
    [DataField]
    public EntProtoId? Flash;

    [DataField]
    public SoundSpecifier? ChargeSound;

    /// <summary>
    ///     The strike, for anyone within <see cref="NearRange"/> tiles on the same floor.
    /// </summary>
    [DataField]
    public SoundSpecifier? Sound;

    /// <summary>
    ///     The thunder, for anyone past <see cref="NearRange"/> or on another floor, fading to nothing at
    ///     <see cref="FarRange"/>.
    /// </summary>
    [DataField]
    public SoundSpecifier? FarSound;

    [DataField]
    public float NearRange = 15;

    [DataField]
    public float FarRange = 80;

    /// <summary>
    ///     How many tiles the thunder travels a second.
    /// </summary>
    [DataField]
    public float ThunderSpeed = 40;

    /// <summary>
    ///     The screens of everyone within this many tiles shake.
    /// </summary>
    [DataField]
    public float ShakeRange = 6;

    [DataField]
    public List<ProtoId<ParticleEffectPrototype>> ChargeParticles = new();

    [DataField]
    public List<ProtoId<ParticleEffectPrototype>> Particles = new();

    [ViewVariables]
    public TimeSpan? HitsAt;
}
