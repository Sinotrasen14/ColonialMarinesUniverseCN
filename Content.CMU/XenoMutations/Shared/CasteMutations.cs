using System.Numerics;
using Robust.Shared.GameStates;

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

/// <summary>Raised on a xeno for each target its Tail Sweep hits.</summary>
[ByRefEvent]
public readonly record struct CMUTailSweepHitEvent(EntityUid Target);
