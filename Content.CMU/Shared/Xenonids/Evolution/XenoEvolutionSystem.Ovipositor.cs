using Content.Shared.CMU14.Xenonids.Evolution;
using Content.Shared.GameTicking.Components;

namespace Content.Shared._RMC14.Xenonids.Evolution;

public sealed partial class XenoEvolutionSystem
{
    /// <summary>How fast a hive evolves without an ovipositor, or null if it cannot. Rules only exist on the server.</summary>
    public float? CMUNoOvipositorMultiplier()
    {
        var rules = EntityQueryEnumerator<ActiveGameRuleComponent, CMUOvipositorOptionalRuleComponent>();
        return rules.MoveNext(out _, out var rule) ? rule.Multiplier : null;
    }

    private XenoEvolveBuiState CMUEvolveState(EntityUid? hive)
    {
        var lacking = LackingOvipositorForHive(hive);
        var slowed = lacking && CMUNoOvipositorMultiplier() != null;
        return new XenoEvolveBuiState(lacking && !slowed, slowed);
    }
}
