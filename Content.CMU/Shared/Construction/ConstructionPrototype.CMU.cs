using Content.Shared._RMC14.Construction.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Shared.Construction.Prototypes;

public sealed partial class ConstructionPrototype
{
    /// <summary>
    /// Use this in-hand recipe's delay for the initial player build. Construction robots still use the graph steps.
    /// </summary>
    [DataField("cmuBuildTimeFrom")]
    public ProtoId<RMCConstructionPrototype>? CMUBuildTimeFrom;
}
