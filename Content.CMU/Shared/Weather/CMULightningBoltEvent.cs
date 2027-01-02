using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Shared.CMU14.Weather;

/// <summary>
///     Tells clients to draw a lightning bolt from the sky to this spot.
/// </summary>
[Serializable, NetSerializable]
public sealed class CMULightningBoltEvent(MapCoordinates coords) : EntityEventArgs
{
    public readonly MapCoordinates Coords = coords;
}
