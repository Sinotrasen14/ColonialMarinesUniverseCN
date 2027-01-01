namespace Content.Shared.CMU14.WeedKiller;

/// <summary>Use this landing point and tile radius instead of linked areas.</summary>
[RegisterComponent]
public sealed partial class CMUWeedKillerRadiusComponent : Component
{
    [DataField(required: true)]
    public int Radius;
}
