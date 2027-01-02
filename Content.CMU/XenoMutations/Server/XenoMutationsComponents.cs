using Content.Shared.CMU14.XenoMutations;
using Robust.Shared.Prototypes;

namespace Content.Server.CMU14.XenoMutations;

/// <summary>
///     Biomass and mutations, after TGMC: every xeno but the excluded castes earns biomass of its own and spends it on
///     mutations. Rates are per minute.
/// </summary>
[RegisterComponent, Access(typeof(CMUXenoMutationsRuleSystem))]
public sealed partial class CMUXenoMutationsRuleComponent : Component
{
    /// <summary>Passive income stops here. Refunds from evolving can go past it.</summary>
    [DataField]
    public float MaxBiomass = 100;

    /// <summary>Given at once to every xeno for each stage completed on any disk printer. Later xenos catch up.</summary>
    [DataField]
    public float BiomassPerStage = 2;

    /// <summary>Stages past this many, over all printers, give nothing. Three disks of five stages.</summary>
    [DataField]
    public int MaxStages = 15;

    // CMU: the disk stages are the only source of biomass; these are off. TGMC's values were 0.5 for the queen, 5 for
    // nesting, 0.05 for each host, 1 for the reactors and 0.75 for each mutation tower.
    /// <summary>Earned by every xeno while its hive has a living queen.</summary>
    [DataField]
    public float QueenIncome;

    /// <summary>Given at once to the xeno that nests a host, each host counted once.</summary>
    [DataField]
    public float NestBiomass;

    /// <summary>The instant nest gain does not take a xeno past this.</summary>
    [DataField]
    public float NestBiomassCap = 50;

    /// <summary>Income the whole hive gains for good with each host nested or burst.</summary>
    [DataField]
    public float HostIncome;

    [DataField]
    public float MaxHostIncome = 1.5f;

    /// <summary>Earned in full when every corruptible reactor is corrupted, and in proportion otherwise.</summary>
    [DataField]
    public float ReactorIncome;

    /// <summary>Added to a mutation's cost for each one the xeno already has, every tier counted.</summary>
    [DataField]
    public int CostPerMutation;

    /// <summary>Castes with no biomass, so no mutations either, by xeno role.</summary>
    [DataField]
    public HashSet<string> Excluded = ["CMXenoLarva", "CMXenoParasite", "CMXenoLesserDrone"];

    public Dictionary<EntityUid, float> HiveHostIncome = new();

    public TimeSpan NextUpdate;
}

/// <summary>A xeno's biomass and every mutation it has bought, replaced tiers included.</summary>
[RegisterComponent, Access(typeof(CMUXenoMutationsRuleSystem))]
public sealed partial class CMUBiomassComponent : Component
{
    [ViewVariables(VVAccess.ReadWrite)]
    public float Biomass;

    [ViewVariables]
    public List<ProtoId<CMUXenoMutationPrototype>> Mutations = new();

    /// <summary>Disk stages it has been given biomass for, kept on evolving so that none pays twice.</summary>
    [ViewVariables]
    public int Stages;

    /// <summary>What the mutations cost, refunded on evolving.</summary>
    [ViewVariables]
    public int Spent;

    public EntityUid? Action;
}

/// <summary>A host that has already paid out biomass for being nested.</summary>
[RegisterComponent]
public sealed partial class CMUBiomassHostComponent : Component;

/// <summary>Regeneration: heals a share of the xeno's health on a timer.</summary>
[RegisterComponent, Access(typeof(CMUMutationServerEffectsSystem))]
public sealed partial class CMUMutationRegenerationComponent : Component
{
    [DataField]
    public float HealFraction = 0.008f;

    [DataField]
    public TimeSpan Interval = TimeSpan.FromSeconds(5);

    /// <summary>Damage stops the healing for this long.</summary>
    [DataField]
    public TimeSpan DamagePause = TimeSpan.FromSeconds(10);

    public TimeSpan NextHeal;
}

/// <summary>Ionize: a larger plasma cap. RMC plasma regenerates as a share of the cap, so regen grows with it.</summary>
[RegisterComponent, Access(typeof(CMUMutationServerEffectsSystem))]
public sealed partial class CMUMutationIonizeComponent : Component
{
    [DataField]
    public float MaxPlasmaMultiplier = 1.15f;

    /// <summary>The cap before the mutation, restored when it goes.</summary>
    public int? BaseMaxPlasma;
}

/// <summary>
///     Pheromones: a free aura of its own, apart from the caste's pheromones, given off by an emitter that rides
///     on the xeno.
/// </summary>
[RegisterComponent, Access(typeof(CMUMutationServerEffectsSystem))]
public sealed partial class CMUMutationPheromonesComponent : Component
{
    [DataField(required: true)]
    public EntProtoId Emitter;

    public EntityUid? EmitterUid;

    public EntityUid? Action;
}

/// <summary>A hive structure that adds to the passive biomass of every xeno in its hive.</summary>
[RegisterComponent]
public sealed partial class CMUMutationTowerComponent : Component
{
    [DataField]
    public float Income;
}
