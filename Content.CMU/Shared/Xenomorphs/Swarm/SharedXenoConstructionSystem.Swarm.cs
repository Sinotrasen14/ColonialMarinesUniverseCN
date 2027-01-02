using Content.Shared.CMU14.Xenomorphs.Swarm;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Xenonids.Construction;

public sealed partial class SharedXenoConstructionSystem
{
    /// <summary>AI chooses from its native caste build list before performing the regular action.</summary>
    public bool TryChooseSwarmStructure(EntityUid lesser, EntProtoId structure)
    {
        if (!HasComp<CMUSwarmLesserComponent>(lesser) ||
            !TryComp<XenoConstructionComponent>(lesser, out var construction) ||
            !construction.CanBuild.Contains(structure))
            return false;

        construction.BuildChoice = structure;
        Dirty(lesser, construction);
        return true;
    }

    /// <summary>Makes an AI xeno secrete so many times as fast as its caste does.</summary>
    public void SetSwarmBuildSpeed(EntityUid lesser, float speed)
    {
        if (!HasComp<CMUSwarmLesserComponent>(lesser) || speed <= 0 ||
            !TryComp<XenoConstructionComponent>(lesser, out var construction) ||
            Prototype(lesser) is not { } caste ||
            !caste.TryComp(out XenoConstructionComponent? normal, _compFactory))
            return;

        construction.BuildDelay = normal.BuildDelay / speed;
        Dirty(lesser, construction);
    }
}
