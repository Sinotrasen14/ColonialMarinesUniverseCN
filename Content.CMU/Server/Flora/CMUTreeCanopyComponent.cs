namespace Content.Server.CMU14.Flora;

/// <summary>
/// World-space sprite bounds in tiles relative to the trunk. The tree collider
/// alone omits the branches that can overdraw a landed deck.
/// </summary>
[RegisterComponent]
public sealed partial class CMUTreeCanopyComponent : Component
{
    [DataField(required: true)]
    public Box2 Bounds;
}
