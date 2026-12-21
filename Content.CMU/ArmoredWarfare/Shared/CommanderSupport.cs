using Content.Shared.Actions;
using Robust.Shared.GameStates;
using Robust.Shared.Map;

namespace Content.Shared.CMU14.ArmoredWarfare;

public enum CommanderSupportKind : byte
{
    Artillery,
    Illumination,
    Smoke,
}

public static class CommanderSupportRules
{
    // Store points in half-point units so spending and recovery are exact.
    public const int MaxPoints = 10;
    public static readonly TimeSpan RecoveryInterval = TimeSpan.FromMinutes(1);
    public const int ArtillerySpread = 3;
    public static readonly TimeSpan ShellFlightTime = TimeSpan.FromSeconds(4);
    public static readonly TimeSpan ImpactWarningTime = TimeSpan.FromSeconds(2);

    public static int Cost(CommanderSupportKind kind) => kind switch
    {
        CommanderSupportKind.Artillery => 7,
        CommanderSupportKind.Illumination => 4,
        CommanderSupportKind.Smoke => 2,
        _ => int.MaxValue,
    };
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CMUCommanderSupportComponent : Component
{
    public override bool SendOnlyToOwner => true;

    [AutoNetworkedField]
    public int Points = CommanderSupportRules.MaxPoints;

    [AutoNetworkedField]
    public EntityUid? ObservationVehicle;

    public TimeSpan NextRecovery;
    public EntityUid? ArtilleryAction;
    public EntityUid? IlluminationAction;
    public EntityUid? SmokeAction;
}

[RegisterComponent, NetworkedComponent]
public sealed partial class CMUCommanderSupportActionComponent : Component;

public sealed partial class CommanderSupportActionEvent : WorldTargetActionEvent
{
    [DataField(required: true)]
    public CommanderSupportKind Kind;
}

[RegisterComponent]
public sealed partial class CMUCommanderSmokeShellComponent : Component;

[RegisterComponent]
public sealed partial class CMUCommanderSupportShellComponent : Component
{
    public MapId TargetMap;
}

public sealed partial class CommanderSupportTargetingSystem : EntitySystem
{
    [Dependency] private SharedTransformSystem _transform = default!;

    public bool CanTarget(EntityUid user, EntityCoordinates target)
    {
        if (!TryComp(user, out CMUCommanderSupportComponent? support) ||
            support.ObservationVehicle is not { } vehicle || !Exists(vehicle) ||
            !target.IsValid(EntityManager))
            return false;

        var map = _transform.GetMapId(vehicle);
        return map != MapId.Nullspace && _transform.GetMapId(target) == map;
    }
}
