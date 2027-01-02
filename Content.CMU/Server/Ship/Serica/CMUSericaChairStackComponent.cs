using Robust.Shared.Prototypes;

namespace Content.Server.CMU14.Ship.Serica;

[RegisterComponent]
public sealed partial class CMUSericaChairStackComponent : Component
{
    [DataField(required: true)]
    public EntProtoId Next;

    public bool Empty;
}
