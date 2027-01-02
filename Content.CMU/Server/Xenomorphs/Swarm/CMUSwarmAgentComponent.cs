using Content.Shared.CMU14.Xenomorphs.Swarm;
using Robust.Shared.Map;

namespace Content.Server.CMU14.Xenomorphs.Swarm;

/// <summary>Orders belong to the unit, never to an ovi UI or its temporary selection.</summary>
[RegisterComponent]
public sealed partial class CMUSwarmAgentComponent : Component
{
    public int Squad;
    public int Number;
    public CMUSwarmAggression Aggression = CMUSwarmAggression.Aggressive;
    public CMUSwarmOrder? Order;
    public EntityCoordinates? Home;
    public EntityCoordinates? Destination;
    public int Waypoint;
    public int FormationSlot;
    public TimeSpan PauseUntil;
    public TimeSpan RestAt;
    public TimeSpan WakeAt;
    public TimeSpan MoveUntil;
    public TimeSpan NextWork;
    public TimeSpan NextSense;
    public bool Slow;
    /// <summary>CNCMU: attacks humans of any faction, not just hostile ones.</summary>
    public bool AttacksAllHumans;
    /// <summary>CNCMU: who a member that keeps its distance is fighting.</summary>
    public EntityUid? RangedTarget;
    public TimeSpan RangedUntil;
    /// <summary>CNCMU: it only claws at whoever it passes, while it falls back or keeps its distance.</summary>
    public bool ClawsInPassing;
    /// <summary>CNCMU: runs from enemies and never attacks.</summary>
    public bool AvoidsCombat;
    public TimeSpan FleeUntil;
    /// <summary>CNCMU: what it melts with acid.</summary>
    public CMUMeltTargets Melts;
    public EntityUid? MeltTarget;
    /// <summary>CNCMU: what it claws at after it was stuck there for long, and when it gives up on reaching that.</summary>
    public EntityUid? SmashTarget;
    public TimeSpan SmashUntil;
    /// <summary>CNCMU: when it was last free to break its way through. Never while it fights, retreats or answers a call.</summary>
    public TimeSpan BreachLook;
    /// <summary>CNCMU: until then it looks for a way with something to break to a target close by.</summary>
    public TimeSpan CloseBreachUntil;
    /// <summary>CNCMU: until then it goes around, as it met something it cannot break.</summary>
    public TimeSpan DetourUntil;
    public TimeSpan MeltUntil;
    public TimeSpan NextMelt;
    public TimeSpan NextMeltSearch;
    /// <summary>CNCMU: where it last got ahead, to notice when something blocks it.</summary>
    public MapCoordinates ProgressAt;
    public TimeSpan ProgressSince;
    public TimeSpan LastProgressLook;
    public TimeSpan NextBlockedLook;
    /// <summary>CNCMU: the way to something it was called to melt, because others are stuck there.</summary>
    public CMUSwarmOrder? AcidCall;
    public TimeSpan AcidCallUntil;
    public EntityCoordinates AcidCallStand;
    /// <summary>CNCMU: the sentry or mounted gun it claws at.</summary>
    public EntityUid? WeaponTarget;
    public TimeSpan WeaponUntil;
    public TimeSpan NextWeapon;
    /// <summary>CNCMU: it only goes for weapons near this, such as the armed bomb. Null for any.</summary>
    public EntityUid? WeaponArea;
    /// <summary>CNCMU: the object it was last told to use, such as the armed bomb.</summary>
    public EntityUid? UsedObject;
    /// <summary>CNCMU: where a badly hurt member heals. Null when it is not falling back.</summary>
    public EntityUid? Refuge;
    public TimeSpan RetreatUntil;
    public TimeSpan NextRetreat;
    /// <summary>CNCMU: a boiler that keeps away until it can bombard again.</summary>
    public bool Recharges;
    /// <summary>CNCMU: it is at its refuge for that, not to heal.</summary>
    public bool RefugeToRecharge;
}

public sealed class CMUSwarmOrder
{
    public CMUSwarmOrderKind Kind;
    public CMUSwarmStructure Structure;
    public EntityUid? Follow;
    public readonly List<EntityUid> Flags = new();
    public EntityUid? Worker;
    public bool Complete;
    /// <summary>CNCMU: fights whatever it meets on the way, however far from the flag.</summary>
    public bool Hunt;
    public int NextSlot;
    /// <summary>CNCMU: the object each flag stands next to.</summary>
    public readonly Dictionary<EntityUid, EntityUid> Beside = new();
    /// <summary>CNCMU: the last route across the map someone with this order planned, for others who start nearby.</summary>
    public CMUSwarmSharedRoute? Route;
    /// <summary>CNCMU: searches in a row that found no way to where this order leads.</summary>
    public int RouteFailures;
    public TimeSpan NextRouteFailure;
    /// <summary>CNCMU: until then others are preferred, as no way leads there.</summary>
    public TimeSpan UnreachableUntil;
    /// <summary>CNCMU: the same, as nobody could open what is in the way there.</summary>
    public TimeSpan BlockedUntil;
    /// <summary>CNCMU: those with this order break what is in their way even if they need help with it, as there is no other way.</summary>
    public bool Breach;
}

public sealed class CMUSwarmSharedRoute
{
    public MapCoordinates Start;
    public MapCoordinates Target;
    public TimeSpan PlannedAt;
    /// <summary>Empty while it is being planned, or when there was no way.</summary>
    public readonly List<EntityCoordinates> Points = new();
    /// <summary>The tiles in between, on this grid.</summary>
    public readonly List<Vector2i> Tiles = new();
    public EntityUid Grid;
    public float Length;
    /// <summary>What has to be broken at the end of the way.</summary>
    public EntityCoordinates? Obstacle;
    /// <summary>It was planned by someone who breaks what is in the way.</summary>
    public bool Breach;
    public bool Pending;
}

[RegisterComponent]
public sealed partial class CMUSwarmCommanderComponent : Component
{
    public readonly List<EntityUid> Actions = new();
    public readonly List<EntityUid> Selection = new();
    public CMUSwarmOrderKind? Pending;
    public CMUSwarmStructure Structure;
    public bool Append;
    public TimeSpan NextCommand;
    public TimeSpan NextUi;
}
