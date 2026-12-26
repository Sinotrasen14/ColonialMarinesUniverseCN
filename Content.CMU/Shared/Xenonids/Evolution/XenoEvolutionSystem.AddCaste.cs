using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Xenonids.Evolution;

public sealed partial class XenoEvolutionSystem
{
    /// <summary>Lets this xeno also evolve into <paramref name="caste"/>, for castes only some game modes allow.</summary>
    public void CMUAddEvolution(Entity<XenoEvolutionComponent?> xeno, EntProtoId caste)
    {
        if (!Resolve(xeno, ref xeno.Comp, false) || xeno.Comp.EvolvesTo.Contains(caste))
            return;

        xeno.Comp.EvolvesTo.Add(caste);
        Dirty(xeno, xeno.Comp);
    }
}
