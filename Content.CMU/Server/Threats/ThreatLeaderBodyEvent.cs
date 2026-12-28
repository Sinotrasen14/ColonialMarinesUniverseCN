using Robust.Shared.Prototypes;

namespace Content.Server.CMU14.Threats;

/// <summary>Broadcast right before a threat's leader spawns, so that a game mode can give them another body.</summary>
[ByRefEvent]
public record struct ThreatLeaderBodyEvent(EntProtoId Body);
