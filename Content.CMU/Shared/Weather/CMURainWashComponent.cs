namespace Content.Shared.CMU14.Weather;

/// <summary>
///     Marks a weather status effect as rain. Rain washes puddles away and shows up cloaked Yautja.
/// </summary>
[RegisterComponent]
public sealed partial class CMURainWashComponent : Component
{
    /// <summary>
    ///     Units each exposed puddle loses per wash.
    /// </summary>
    [DataField]
    public float UnitsPerTick = 5f;
}
