using Content.Shared.FixedPoint;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared.CMU14.Weather;

/// <summary>
///     A map siren that sounds weather warnings locally instead of across the map.
/// </summary>
[RegisterComponent, Access(typeof(CMUWeatherSystem))]
public sealed partial class CMUWeatherSirenComponent : Component
{
    [DataField]
    public SoundSpecifier Sound = new SoundPathSpecifier("/Audio/CMU14/Weather/weather_warning_varadero.ogg");

    [DataField]
    public LocId Message = "cmu-weather-siren-message";

    /// <summary>
    ///     Damage that wrecks the siren. It stays silent until someone repairs it below this. Its
    ///     <c>Destructible</c> says when it is gone for good.
    /// </summary>
    [DataField]
    public FixedPoint2 WreckDamage = 100;

    [DataField]
    public SoundSpecifier WreckSound = new SoundCollectionSpecifier("MetalBreak");

    [DataField]
    public EntProtoId WreckEffect = "EffectSparks";

    [ViewVariables]
    public bool Wrecked;

    /// <summary>
    ///     Players this close see the siren's popup; the nearest siren wins when several are in range.
    /// </summary>
    [DataField]
    public float PopupRange = 7f;
}

[Serializable, NetSerializable]
public enum CMUWeatherSirenVisuals : byte
{
    Wrecked,
}
