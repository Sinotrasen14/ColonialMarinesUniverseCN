using Robust.Shared.GameStates;

namespace Content.Shared.CMU14.WeedKiller;

/// <summary>Active resin suppression on the landing grid, including unassigned tiles.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CMUWeedKillerZoneComponent : Component
{
    [DataField, AutoNetworkedField]
    public Vector2i Center;

    [DataField, AutoNetworkedField]
    public int Radius;

    public static bool Contains(Vector2i center, int radius, Vector2i tile)
    {
        var diff = tile - center;
        return diff.X * diff.X + diff.Y * diff.Y <= radius * radius;
    }
}
