using Content.Shared.DoAfter;
using Robust.Shared.Map;

namespace Content.Server.CMU14.Expeditions;

public sealed partial class CMUExpeditionAgentComponent
{
    public EntityCoordinates? AssaultDestination;
    public bool AssaultObjectiveSecured;
    public EntityCoordinates? AssaultBoundDestination;
    public TimeSpan AssaultNextBound;
    public TimeSpan NextAssaultRoute;
    public int AssaultBoundsCompleted;
    public string AssaultDecision = "none";
    public EntityUid? AssaultTransport;
    public EntityUid? AssaultHatch;
    public EntityUid? FailedHatch;
    public DoAfterId? ExitAction;
    public TimeSpan NextHatchSearch;
    public TimeSpan HatchProgressAt;
    public EntityCoordinates? HatchProgressPoint;
    public EntityCoordinates? DodgePoint;
    public EntityUid? DodgeVehicle;
    public TimeSpan DodgeUntil;
}
