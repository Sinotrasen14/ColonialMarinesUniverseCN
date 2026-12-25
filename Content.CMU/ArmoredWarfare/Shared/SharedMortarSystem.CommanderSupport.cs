using Content.Shared.CMU14.ArmoredWarfare;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Mortar;

public abstract partial class SharedMortarSystem
{
    public void QueueCommanderSupportShell(EntityUid user, EntProtoId prototype,
        MapCoordinates impact, TimeSpan launchDelay)
    {
        var shell = Spawn(prototype, MapCoordinates.Nullspace);
        var mortarShell = Comp<MortarShellComponent>(shell);
        var time = _timing.CurTime + launchDelay;
        var active = new ActiveMortarShellComponent
        {
            User = user,
            Coordinates = _transform.ToCoordinates(impact),
            WarnAt = time,
            ImpactWarnAt = time + CommanderSupportRules.ShellFlightTime - CommanderSupportRules.ImpactWarningTime,
            LandAt = time + CommanderSupportRules.ShellFlightTime,
            CarvesZLevels = mortarShell.CarvesZLevels,
            CreatesZLevelOpening = mortarShell.CreatesZLevelOpening || mortarShell.CarvesZLevels,
            CarveOpeningTile = mortarShell.CarveOpeningTile,
            CarveFringeTile = mortarShell.CarveFringeTile,
            CarveFringeRadius = mortarShell.CarveFringeRadius,
            CarveDelay = mortarShell.CarveDelay,
            CarveImpactsRemaining = mortarShell.MaxCarveImpacts,
        };
        EnsureComp<CMUCommanderSupportShellComponent>(shell).TargetMap = impact.MapId;
        AddComp(shell, active, true);
    }
}
