using System.Numerics;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Shared.CMU14.XenoMutations;

/// <summary>Enhanced Strength: Fling throws farther.</summary>
[RegisterComponent]
public sealed partial class CMUMutationFlingComponent : Component
{
    [DataField]
    public float Range = 2;
}

/// <summary>Upfront Evasion: the runner's evasion after heavy damage lasts longer.</summary>
[RegisterComponent]
public sealed partial class CMUMutationEvasionComponent : Component
{
    [DataField]
    public TimeSpan Duration = TimeSpan.FromSeconds(2);
}

/// <summary>Head Slam: Pounce stuns for less, but dazes.</summary>
[RegisterComponent]
public sealed partial class CMUMutationHeadSlamComponent : Component
{
    [DataField]
    public float StunMultiplier = 0.25f;

    [DataField]
    public TimeSpan Daze = TimeSpan.FromSeconds(2);
}

/// <summary>Right Here: Pounce slashes its target, weaker the farther it flew.</summary>
[RegisterComponent]
public sealed partial class CMUMutationPounceSlashComponent : Component
{
    [DataField]
    public float SlashMultiplier = 0.75f;

    /// <summary>Share of the slash lost for each tile after the first.</summary>
    [DataField]
    public float LossPerTile = 0.2f;
}

/// <summary>Hip Fire: a quick Bombard in exchange for long-range sight.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CMUMutationHipFireComponent : Component
{
    [DataField]
    public float DelayMultiplier = 0.4f;
}

/// <summary>Binoculars: Bombard and long-range sight reach farther, but the sight is slower to use.</summary>
[RegisterComponent]
public sealed partial class CMUMutationBinocularsComponent : Component
{
    [DataField]
    public int Range = 4;

    [DataField]
    public float SightDelayMultiplier = 2.5f;
}

/// <summary>Earthquake: a wider, weaker stomp.</summary>
[RegisterComponent]
public sealed partial class CMUMutationEarthquakeComponent : Component
{
    [DataField]
    public float Range = 1;

    [DataField]
    public float DamageMultiplier = 0.6f;
}

/// <summary>Power Spin: Tail Sweep throws farther and slows.</summary>
[RegisterComponent]
public sealed partial class CMUMutationPowerSpinComponent : Component
{
    [DataField]
    public float Knockback = 1;

    /// <summary>Runs from the hit, so the sweep's own stun uses up part of it.</summary>
    [DataField]
    public TimeSpan Slow = TimeSpan.FromSeconds(4);
}

/// <summary>Slow and Steady: lets the xeno walk while fortified.</summary>
[RegisterComponent]
public sealed partial class CMUMutationMobileFortifyComponent : Component;

/// <summary>Acid Sweat: a burning xeno puts itself out for plasma.</summary>
[RegisterComponent]
public sealed partial class CMUMutationAcidSweatComponent : Component
{
    [DataField]
    public int PlasmaCost = 15;

    [DataField]
    public TimeSpan Interval = TimeSpan.FromSeconds(1);

    public TimeSpan NextCheck;
}

/// <summary>Deep Slash: Scissor Cut pierces armor.</summary>
[RegisterComponent]
public sealed partial class CMUMutationDeepSlashComponent : Component
{
    [DataField]
    public int ArmorPiercing = 15;
}

/// <summary>Sneak Attack: Pounce slashes its target when it comes out of hiding, and ends the hiding.</summary>
[RegisterComponent]
public sealed partial class CMUMutationSneakAttackComponent : Component
{
    [DataField]
    public float SlashMultiplier = 1.25f;

    /// <summary>How long the xeno has to have been hiding.</summary>
    [DataField]
    public TimeSpan Delay = TimeSpan.FromSeconds(3);

    /// <summary>When the xeno was last seen not hiding.</summary>
    public TimeSpan Since;
}

/// <summary>Hit and Run: Charge Spit comes back sooner and still gives its speed and armor, but no stronger spit.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CMUMutationHitAndRunComponent : Component
{
    [DataField]
    public float CooldownMultiplier = 0.6f;
}

/// <summary>Weed Specialist: cheaper weed nodes.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CMUMutationWeedCostComponent : Component
{
    [DataField, AutoNetworkedField]
    public float CostMultiplier = 0.65f;
}

/// <summary>Friendly Toss and Friendly Crest: Fling also throws hivemates, harmlessly and with a shorter cooldown.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CMUMutationFriendlyFlingComponent : Component
{
    [DataField, AutoNetworkedField]
    public float CooldownMultiplier = 0.25f;
}

/// <summary>Zoomies: speed for armor. TGMC ties it to the warrior's Agility, which RMC's does not have.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CMUMutationZoomiesComponent : Component
{
    [DataField, AutoNetworkedField]
    public float SpeedMultiplier = 1.15f;

    [DataField, AutoNetworkedField]
    public int ArmorLoss = 15;
}

/// <summary>Healing Sting: Drain Sting heals more.</summary>
[RegisterComponent]
public sealed partial class CMUMutationHealingStingComponent : Component
{
    [DataField]
    public float HealMultiplier = 1.75f;
}

/// <summary>Constant Surge: every Drain Sting gives a surge, whose armor grows with the target's toxin.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CMUMutationConstantSurgeComponent : Component
{
    [DataField]
    public float ArmorPerStack = 1.25f;
}

/// <summary>Comforting Acid: intoxicated enemies next to the xeno heal it.</summary>
[RegisterComponent]
public sealed partial class CMUMutationComfortingAcidComponent : Component
{
    [DataField]
    public float HealPerStack = 1.5f;

    [DataField]
    public float Range = 1.5f;

    [DataField]
    public TimeSpan Interval = TimeSpan.FromSeconds(2);

    public TimeSpan NextHeal;
}

/// <summary>Acidic Slasher: fast, weak slashes that always intoxicate.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CMUMutationAcidicSlasherComponent : Component
{
    [DataField, AutoNetworkedField]
    public float DamageMultiplier = 0.5f;

    /// <summary>Seconds taken off the time between slashes.</summary>
    [DataField, AutoNetworkedField]
    public float DelayReduction = 0.1f;

    [DataField]
    public int Stacks = 2;
}

/// <summary>Imbued Claws: the drain surge gives melee damage instead of armor, a percent for each point and some more.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CMUMutationImbuedClawsComponent : Component
{
    [DataField, AutoNetworkedField]
    public float ExtraDamage = 0.15f;
}

/// <summary>Toxic Blood: damage taken intoxicates the enemies around.</summary>
[RegisterComponent]
public sealed partial class CMUMutationToxicBloodComponent : Component
{
    [DataField]
    public FixedPoint2 DamagePerStack = 60;

    [DataField]
    public float Range = 2;

    public FixedPoint2 Damage;
}

/// <summary>Circular Acid: Spray Acid covers a circle around the xeno.</summary>
[RegisterComponent]
public sealed partial class CMUMutationCircularAcidComponent : Component
{
    [DataField]
    public float Range = 3;
}

/// <summary>Acid Trail: a xeno with enough plasma leaves short-lived acid on the tiles it leaves.</summary>
[RegisterComponent]
public sealed partial class CMUMutationAcidTrailComponent : Component
{
    [DataField]
    public EntProtoId Acid = "XenoAcidSprayWeak";

    [DataField]
    public int PlasmaCost = 5;

    /// <summary>Share of its plasma the xeno has to have.</summary>
    [DataField]
    public float MinPlasma = 0.5f;

    public EntityCoordinates? LastTile;
}

/// <summary>Wide Pheromones: weaker pheromones that reach farther.</summary>
[RegisterComponent]
public sealed partial class CMUMutationWidePheromonesComponent : Component
{
    [DataField]
    public int Range = 6;

    [DataField]
    public FixedPoint2 StrengthLoss = 0.5;
}

/// <summary>Breathtaking Spin: Tail Sweep deals more damage, but to stamina, and no longer stuns.</summary>
[RegisterComponent]
public sealed partial class CMUMutationBreathtakingSpinComponent : Component
{
    [DataField]
    public float DamageMultiplier = 1.75f;

    /// <summary>The sweep's own damage and stun, put back when the mutation goes.</summary>
    public DamageSpecifier? Damage;

    public TimeSpan Paralyze;
}

/// <summary>Hugger Overflow: a well-stocked carrier drops a parasite when it is stunned.</summary>
[RegisterComponent]
public sealed partial class CMUMutationHuggerOverflowComponent : Component
{
    [DataField]
    public int MinParasites = 7;

    /// <summary>One stun can count more than once, and several can follow each other.</summary>
    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromSeconds(5);

    public TimeSpan NextDrop;
}

/// <summary>Shared Cure: part of what Psychic Cure heals also heals the Shrike.</summary>
[RegisterComponent]
public sealed partial class CMUMutationSharedCureComponent : Component
{
    [DataField]
    public float Share = 0.35f;
}

/// <summary>Resistant Cure: Psychic Cure makes its target and the Shrike fireproof for a while.</summary>
[RegisterComponent]
public sealed partial class CMUMutationResistantCureComponent : Component
{
    [DataField]
    public TimeSpan Duration = TimeSpan.FromSeconds(50);
}

/// <summary>Fireproof for a while, from Resistant Cure.</summary>
[RegisterComponent]
public sealed partial class CMUMutationFireproofComponent : Component
{
    public TimeSpan Until;
}

/// <summary>Smashing Fling: Psychic Fling hurts, and stuns only on hitting something.</summary>
[RegisterComponent]
public sealed partial class CMUMutationSmashingFlingComponent : Component
{
    [DataField]
    public float SlashMultiplier = 1.25f;

    [DataField]
    public TimeSpan Paralyze = TimeSpan.FromSeconds(1);
}

/// <summary>Body Fling: Psychic Fling can throw hivemates at enemies.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CMUMutationBodyFlingComponent : Component
{
    [DataField]
    public float SlashMultiplier = 1.25f;

    [DataField]
    public TimeSpan Paralyze = TimeSpan.FromSeconds(2);
}

/// <summary>Gravity Tide: Unrelenting Force pulls enemies in before it pushes them away, farther than before.</summary>
[RegisterComponent]
public sealed partial class CMUMutationGravityTideComponent : Component
{
    [DataField]
    public float ExtraDistance = 3;

    [DataField]
    public TimeSpan PullTime = TimeSpan.FromSeconds(0.5);

    public TimeSpan? PushAt;
}

/// <summary>Deflective Force: Unrelenting Force sends projectiles back, and enough of them shorten its cooldown.</summary>
[RegisterComponent]
public sealed partial class CMUMutationDeflectiveForceComponent : Component
{
    [DataField]
    public TimeSpan Duration = TimeSpan.FromSeconds(0.5);

    [DataField]
    public FixedPoint2 RefundDamage = 50;

    [DataField]
    public float CooldownMultiplier = 0.4f;

    public TimeSpan Until;

    public FixedPoint2 Damage;

    public bool Refunded;
}

/// <summary>Cautious Mind: a shield that is disrupted while intact detonates.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CMUMutationCautiousMindComponent : Component
{
}

/// <summary>Draining Blast: Psychic Blast drains stamina, and only knocks down the one it hits directly.</summary>
[RegisterComponent]
public sealed partial class CMUMutationDrainingBlastComponent : Component
{
    [DataField]
    public float StaminaMultiplier = 0.7f;

    [DataField]
    public float CooldownMultiplier = 0.9f;
}

/// <summary>Mobile Mind: the Warlock can walk with its shield up, but not detonate it.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CMUMutationMobileMindComponent : Component
{
    [DataField, AutoNetworkedField]
    public float SpeedMultiplier = 0.6f;
}

/// <summary>Flame Dance: Tail Trip moves the fire on a burning dancer to the enemies around it.</summary>
[RegisterComponent]
public sealed partial class CMUMutationFlameDanceComponent : Component
{
    [DataField]
    public float Range = 2;
}

/// <summary>Ebb and Flow: a dodging dancer walks over tables and window frames, but not barricades.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CMUMutationEbbAndFlowComponent : Component
{
    [DataField]
    public float CostMultiplier = 1.25f;
}

/// <summary>Wall Bang: whoever Dislocate or Tail Lash throws into an obstacle is hurt.</summary>
[RegisterComponent]
public sealed partial class CMUMutationWallBangComponent : Component
{
    [DataField]
    public float SlashMultiplier = 0.75f;
}

/// <summary>Unstoppable: a bull charging at nearly full speed cannot be stunned, knocked down, dazed or slowed.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CMUMutationUnstoppableComponent : Component
{
    /// <summary>How many stages below the highest one the immunity starts.</summary>
    [DataField]
    public int StagesBelowMax = 2;
}

/// <summary>Speed Demon: each stage of a charge adds more speed, and each step costs more plasma.</summary>
[RegisterComponent]
public sealed partial class CMUMutationSpeedDemonComponent : Component
{
    [DataField]
    public float SpeedPerStage = 0.04f;

    [DataField]
    public FixedPoint2 PlasmaPerStep = 6;
}

/// <summary>Railgun: a charge speeds up for more stages. They only add speed, not damage.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CMUMutationRailgunComponent : Component
{
    [DataField]
    public int Stages = 4;
}

/// <summary>Acid Release: an acider sprays acid around itself when it falls into critical, once until it is fully healed.</summary>
[RegisterComponent]
public sealed partial class CMUMutationAcidReleaseComponent : Component
{
    [DataField]
    public int Range = 3;

    [DataField]
    public EntProtoId Acid = "XenoAcidSprayStrong";

    public bool Spent;
}

/// <summary>Fully Acid: slashes burn instead of cutting, and the acid they leave is stronger.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CMUMutationFullyAcidComponent : Component
{
    [DataField]
    public float AcidMultiplier = 2;
}

/// <summary>Acid Reserves: corrosive acid is applied faster.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CMUMutationAcidReservesComponent : Component
{
    [DataField]
    public float Speed = 1.75f;
}

/// <summary>Wet Spit: spit that hits a burning hivemate puts out the fire.</summary>
[RegisterComponent]
public sealed partial class CMUMutationWetSpitComponent : Component;

/// <summary>Far Sting: Drain Sting reaches further, but is weaker at that distance.</summary>
[RegisterComponent]
public sealed partial class CMUMutationFarStingComponent : Component
{
    [DataField]
    public float Range = 1;

    /// <summary>Targets further away than this are stung with less potency.</summary>
    [DataField]
    public float FullPotencyRange = 1.5f;

    [DataField]
    public float FarPotency = 0.75f;
}

/// <summary>Automatic Sting: slashing an enemy with enough toxin stacks also uses Drain Sting on them.</summary>
[RegisterComponent]
public sealed partial class CMUMutationAutomaticStingComponent : Component
{
    [DataField]
    public int MinStacks = 12;
}

/// <summary>Costly Travel: Resin Walker leaves short-lived weeds on bare tiles.</summary>
[RegisterComponent]
public sealed partial class CMUMutationCostlyTravelComponent : Component
{
    [DataField]
    public FixedPoint2 PlasmaCost = 20;

    [DataField]
    public EntProtoId Weeds = "CMUXenoWeedsTemporary";

    public EntityCoordinates? LastTile;
}

/// <summary>Rejuvenating Build: secreting a structure heals the builder.</summary>
[RegisterComponent]
public sealed partial class CMUMutationRejuvenatingBuildComponent : Component
{
    /// <summary>How much is healed, as a fraction of the health the xeno has before it falls into critical.</summary>
    [DataField]
    public float Heal = 0.02f;
}

/// <summary>Resin Splash: slashing an enemy covers the floor around them in weak sticky resin.</summary>
[RegisterComponent]
public sealed partial class CMUMutationResinSplashComponent : Component
{
    [DataField]
    public FixedPoint2 PlasmaCost = 160;

    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromSeconds(8);

    [DataField]
    public EntProtoId Resin = "XenoStickyResinWeak";

    public TimeSpan NextSplash;
}

/// <summary>Leapfrog: thrown parasites recover sooner and attack earlier.</summary>
[RegisterComponent]
public sealed partial class CMUMutationLeapfrogComponent : Component
{
    [DataField]
    public float DelayMultiplier = 0.7f;
}

/// <summary>Claw Delivered: eggs this xeno plants open faster, and their parasites need less time to attach.</summary>
[RegisterComponent]
public sealed partial class CMUMutationClawDeliveredComponent : Component
{
    [DataField]
    public float DelayMultiplier = 0.5f;
}

/// <summary>An egg planted by a xeno with Claw Delivered.</summary>
[RegisterComponent]
public sealed partial class CMUQuickEggComponent : Component
{
    [DataField]
    public float DelayMultiplier = 1;
}

/// <summary>Swarm Trap: resin holes this xeno digs hold more parasites, which together stun for less time.</summary>
[RegisterComponent]
public sealed partial class CMUMutationSwarmTrapComponent : Component
{
    [DataField]
    public int ExtraParasites = 2;
}

/// <summary>A resin hole dug by a xeno with Swarm Trap.</summary>
[RegisterComponent]
public sealed partial class CMUSwarmHoleComponent : Component
{
    [DataField]
    public int Capacity = 1;

    [DataField]
    public int Parasites;
}

/// <summary>
///     Borrowed Time: a runner stays up longer after losing all its health, but is slow and cannot attack until then.
///     It works once until the runner is fully healed.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CMUMutationBorrowedTimeComponent : Component
{
    [DataField]
    public TimeSpan ExtraTime = TimeSpan.FromSeconds(2);

    [DataField, AutoNetworkedField]
    public float SpeedMultiplier = 0.6f;

    [AutoNetworkedField]
    public bool Active;

    [AutoNetworkedField]
    public bool Spent;
}

/// <summary>Ingrained Evasion: a runner always has some evasion instead of a lot of it after heavy damage.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CMUMutationIngrainedEvasionComponent : Component
{
    [DataField, AutoNetworkedField]
    public FixedPoint2 Evasion = 30;
}

/// <summary>Passing Glance: while its evasion is active, a runner dazes standing enemies it runs past.</summary>
[RegisterComponent]
public sealed partial class CMUMutationPassingGlanceComponent : Component
{
    [DataField]
    public float Range = 0.7f;

    [DataField]
    public TimeSpan Daze = TimeSpan.FromSeconds(3);

    /// <summary>Who this evasion has already dazed.</summary>
    public readonly HashSet<EntityUid> Dazed = new();
}

/// <summary>Debilitating Strike: a pounce from invisibility slashes instead of stunning.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CMUMutationDebilitatingStrikeComponent : Component
{
    [DataField]
    public float SlashMultiplier = 1.5f;
}

/// <summary>Ambush: attacks after some time spent invisible pierce armor. Turning invisible costs more.</summary>
[RegisterComponent]
public sealed partial class CMUMutationAmbushComponent : Component
{
    [DataField]
    public int ArmorPiercing = 22;

    [DataField]
    public TimeSpan Delay = TimeSpan.FromSeconds(3);

    [DataField]
    public FixedPoint2 ExtraCost = 40;
}

/// <summary>Maul: every pounce slashes instead of stunning, and can be used more often.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CMUMutationMaulComponent : Component
{
    [DataField]
    public float SlashMultiplier = 1;

    [DataField]
    public float CooldownMultiplier = 0.5f;
}

/// <summary>Onslaught: a ravager can charge again much sooner, but an empowered charge no longer stuns.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CMUMutationOnslaughtComponent : Component
{
    [DataField]
    public float CooldownMultiplier = 0.15f;
}

/// <summary>Super Cut: Scissor Cut hits in a cross of four directions after a short delay.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CMUMutationSuperCutComponent : Component
{
    [DataField]
    public TimeSpan Delay = TimeSpan.FromSeconds(0.4);
}

/// <summary>Rapid Fire: Bombard shoots faster globs with small, thin clouds, and recharges sooner.</summary>
[RegisterComponent]
public sealed partial class CMUMutationRapidFireComponent : Component
{
    [DataField]
    public float SpeedMultiplier = 2;

    [DataField]
    public float CooldownMultiplier = 0.4f;

    /// <summary>What is shot in place of each glob.</summary>
    [DataField]
    public Dictionary<EntProtoId, EntProtoId> Globs = new()
    {
        ["XenoBombardAcidProjectile"] = "CMUXenoBombardAcidFast",
        ["XenoBombardNeurotoxinProjectile"] = "CMUXenoBombardNeurotoxinFast",
    };
}

/// <summary>Gaseous Spray: sprayed acid also leaves thin gas of the kind Bombard is set to.</summary>
[RegisterComponent]
public sealed partial class CMUMutationGaseousSprayComponent : Component
{
    /// <summary>The gas for each glob.</summary>
    [DataField]
    public Dictionary<EntProtoId, EntProtoId> Gases = new()
    {
        ["XenoBombardAcidProjectile"] = "CMUSmokeAcidTrail",
        ["XenoBombardNeurotoxinProjectile"] = "CMUSmokeNeurotoxinTrail",
    };
}

public enum CMUMutationArmorCondition : byte
{
    /// <summary>Tough Rock: after standing still for the delay.</summary>
    StandingStill,

    /// <summary>Scout: until the xeno has been on weeds for the delay.</summary>
    OffWeeds,

    /// <summary>Hardened Travel: while Resin Walker is on, which also stops natural plasma regeneration.</summary>
    ResinWalking,
}

/// <summary>Armor that only counts under a condition. The server keeps <see cref="Active"/> up to date.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CMUMutationConditionalArmorComponent : Component
{
    [DataField(required: true), AutoNetworkedField]
    public int Armor;

    [DataField(required: true), AutoNetworkedField]
    public CMUMutationArmorCondition Condition;

    [DataField]
    public TimeSpan Delay;

    [AutoNetworkedField]
    public bool Active;

    /// <summary>When the xeno last moved, or was last off weeds.</summary>
    public TimeSpan Since;

    public Vector2 LastPosition;
}

/// <summary>Raised on a xeno when its projectile hits something of its own hive, which it does not harm.</summary>
[ByRefEvent]
public readonly record struct CMUFriendlyProjectileHitEvent(EntityUid Target);

/// <summary>Raised on a xeno for each target its Tail Sweep hits.</summary>
[ByRefEvent]
public readonly record struct CMUTailSweepHitEvent(EntityUid Target);
