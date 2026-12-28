using Robust.Shared.GameStates;

namespace Content.Shared.CMU14.Xenomorphs.Hive;

/// <summary>
///     Slots a game mode grants this hive from the size of the force it faces. Hives without it, or with a value
///     left null, use the usual rules.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CMUHiveQuotaComponent : Component
{
    /// <summary>Tier 3 xenos the hive may have, in place of its tier 3 fraction.</summary>
    [DataField, AutoNetworkedField]
    public int? TierThreeSlots;

    /// <summary>Living xenos the hive may have before nobody else can join it. AI minions are not counted.</summary>
    [DataField, AutoNetworkedField]
    public int? XenoSlots;

    /// <summary>
    ///     The force the hive faces is still too small for a Queen: nobody can become one, and evolution does not need one.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool QueenLocked;
}
