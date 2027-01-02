namespace Content.Shared._RMC14.Dropship;

/// <summary>
/// A vessel reached the surface. Round progression listens to this event.
/// Flight reporting and FOB selection still require a real dropship and its destination.
/// </summary>
[ByRefEvent]
public readonly record struct CMUPlanetfallEvent(EntityUid Vessel);
