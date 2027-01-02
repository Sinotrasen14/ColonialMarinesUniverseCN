using Content.Shared.Maps;
using Content.Shared.Roles;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Server.CMU14.Eord;

/// <summary>
/// Lets ghosts fight each other as armed humans in a small arena, both during the round and after it ends.
/// Does nothing unless cmu.eord_enabled is on, which also starts the rule in modes that don't mount it.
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

    /// <summary>
    /// Fighters with a kit of their own instead of an outfit and a firearm. Each is as likely as each outfit, but only
    /// <see cref="MaxHeroes"/> of them fight at the same time.
    /// </summary>
    [DataField]
    public List<EntProtoId> Heroes = new();

    [DataField]
    public int MaxHeroes = 1;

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

    /// <summary>Players an admin sends in, a few each tick.</summary>
    public readonly Queue<NetUserId> Drafted = new();
}

/// <summary>A body in the arena. It takes no part in the round.</summary>
[RegisterComponent]
public sealed partial class CMUEordFighterComponent : Component;

/// <summary>One of <see cref="CMUEordRuleComponent.Heroes"/>.</summary>
[RegisterComponent]
public sealed partial class CMUEordHeroComponent : Component;

public sealed class CMUEordFighter
{
    public EntityUid Body;
    public EntityUid Weapon;

    /// <summary>When the body stopped fighting, or null while it still does.</summary>
    public TimeSpan? DownAt;
}
