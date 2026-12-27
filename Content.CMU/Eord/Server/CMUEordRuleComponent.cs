using Content.Shared.Maps;
using Content.Shared.Roles;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Server.CMU14.Eord;

/// <summary>
/// After the round ends, ghosts may fight each other as armed humans in a small arena until the restart.
/// Does nothing unless cmu.eord_enabled is on.
/// </summary>
[RegisterComponent]
public sealed partial class CMUEordRuleComponent : Component
{
    [DataField(required: true)]
    public ProtoId<GameMapPrototype> Map;

    [DataField(required: true)]
    public EntProtoId Body;

    /// <summary>One is worn at random.</summary>
    [DataField(required: true)]
    public List<ProtoId<StartingGearPrototype>> Outfits = new();

    /// <summary>The Gun Game rule whose firearms are handed out at random.</summary>
    [DataField(required: true)]
    public EntProtoId Armory;

    /// <summary>Magazines carried besides the one in the weapon.</summary>
    [DataField]
    public int Magazines = 4;

    [DataField]
    public TimeSpan RespawnDelay = TimeSpan.FromSeconds(5);

    /// <summary>Whether clients were told that they can join.</summary>
    public bool Open;

    /// <summary>The arena could not be loaded, so don't try again on every click.</summary>
    public bool Failed;

    /// <summary>Floor to appear on. Empty until the first player joins and the arena is loaded.</summary>
    public List<EntityCoordinates> Spawns = new();

    public readonly Dictionary<NetUserId, CMUEordFighter> Fighters = new();
}

public sealed class CMUEordFighter
{
    public EntityUid Body;
    public EntityUid Weapon;

    /// <summary>When the body stopped fighting, or null while it still does.</summary>
    public TimeSpan? DownAt;
}
