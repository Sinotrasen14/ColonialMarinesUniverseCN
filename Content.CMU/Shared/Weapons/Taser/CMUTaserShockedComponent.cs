using Robust.Shared.Prototypes;

namespace Content.Shared.CMU14.Weapons.Taser;

/// <summary>
/// Convulsing as if a taser had been held on them for a long time, with no gun or wire. Lightning does this.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
[Access(typeof(CMUTetherTaserSystem))]
public sealed partial class CMUTaserShockedComponent : Component
{
    /// <summary>The taser whose settings the current follows.</summary>
    [DataField]
    public EntProtoId<CMUTetherTaserComponent> Taser;

    [DataField, AutoPausedField]
    public TimeSpan EndsAt;

    [DataField, AutoPausedField]
    public TimeSpan NextPulse;
}
