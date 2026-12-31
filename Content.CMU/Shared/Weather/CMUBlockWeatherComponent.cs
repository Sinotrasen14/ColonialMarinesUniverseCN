using Robust.Shared.GameStates;

namespace Content.Shared.CMU14.Weather;

/// <summary>
///     Blocks weather for anything inside this entity's bounds, such as a small shelter or awning.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CMUBlockWeatherComponent : Component;
