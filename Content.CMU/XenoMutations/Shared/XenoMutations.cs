using Content.Shared._RMC14.Xenonids.Pheromones;
using Content.Shared.Actions;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared.CMU14.XenoMutations;

public enum CMUMutationCategory
{
    Survival,
    Attack,
    Utility,
}

/// <summary>
///     A mutation a xeno buys with biomass. Its effect is the components it adds; buying an upgrade swaps the
///     previous tier's components for its own.
/// </summary>
[Prototype("cmuXenoMutation")]
public sealed partial class CMUXenoMutationPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    [DataField(required: true)]
    public LocId Description;

    [DataField]
    public CMUMutationCategory Category;

    [DataField(required: true)]
    public int Cost;

    /// <summary>The mutation this one upgrades: it has to be owned first, and this one replaces its effect.</summary>
    [DataField]
    public ProtoId<CMUXenoMutationPrototype>? Upgrades;

    /// <summary>The xenos that can buy it, strains listed on their own. Empty means every xeno.</summary>
    [DataField]
    public HashSet<EntProtoId> Castes = new();

    [DataField(required: true)]
    public ComponentRegistry Components = new();
}

/// <summary>The xeno's action that opens the mutation shop.</summary>
public sealed partial class CMUMutationsActionEvent : InstantActionEvent;

/// <summary>The Pheromones mutation's action that picks what its aura gives off.</summary>
public sealed partial class CMUMutationPheromonesActionEvent : InstantActionEvent;

/// <param name="Pheromones">What to give off, or null to stop.</param>
[ByRefEvent]
[Serializable, NetSerializable]
public sealed record CMUMutationPheromonesChosenEvent(XenoPheromones? Pheromones);
