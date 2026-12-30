using Robust.Shared.Audio;
using Robust.Shared.Serialization;

namespace Content.Shared._RMC14.Intel.Tech;

[DataRecord]
[Serializable, NetSerializable]
public sealed partial record TechAnnounceEvent(string Author, string Message, SoundSpecifier? Sound)
{
    public string Team { get; init; } = String.Empty;

    [DataField]
    public string? Overlay { get; init; }

    [DataField]
    public bool Broadcast { get; init; }
}
