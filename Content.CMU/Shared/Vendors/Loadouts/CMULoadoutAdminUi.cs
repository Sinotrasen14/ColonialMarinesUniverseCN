using Content.Shared.Eui;
using Robust.Shared.Network;
using Robust.Shared.Serialization;

namespace Content.Shared.CMU14.Vendors.Loadouts;

/// <summary>What the loadout admin window shows.</summary>
[Serializable, NetSerializable]
public sealed class CMULoadoutAdminEuiState(
    List<CMULoadoutAdminEntry> shared,
    List<CMULoadoutAdminPlayer> blocked,
    CMULoadoutAdminPlayer? player,
    List<CMULoadoutAdminEntry> saved,
    string? notice) : EuiStateBase
{
    /// <summary>Every loadout public this round.</summary>
    public readonly List<CMULoadoutAdminEntry> Shared = shared;

    /// <summary>Who can't share loadouts this round.</summary>
    public readonly List<CMULoadoutAdminPlayer> Blocked = blocked;

    /// <summary>The player last looked up, if they were found.</summary>
    public readonly CMULoadoutAdminPlayer? Player = player;

    /// <summary>All that <see cref="Player"/> has saved.</summary>
    public readonly List<CMULoadoutAdminEntry> Saved = saved;

    /// <summary>What to say about the lookup, already localized.</summary>
    public readonly string? Notice = notice;
}

[Serializable, NetSerializable]
public readonly record struct CMULoadoutAdminPlayer(NetUserId User, string Username);

/// <summary>One public or saved loadout.</summary>
/// <param name="Id">Of a public loadout; 0 for a saved one.</param>
/// <param name="Character">Who shared it, for a public loadout.</param>
/// <param name="GoneItems">How many of its items no longer exist, which makes it look lost to its owner.</param>
[Serializable, NetSerializable]
public sealed record CMULoadoutAdminEntry(
    int Id,
    CMULoadoutAdminPlayer Owner,
    string Character,
    CMULoadoutSummary Loadout,
    string? Note,
    int GoneItems);

/// <summary>Looks up what a player has saved, online or not.</summary>
[Serializable, NetSerializable]
public sealed class CMULoadoutAdminLookupMsg(string player) : EuiMessageBase
{
    public readonly string Player = player;
}

/// <summary>Asks what is in a public loadout, or one of the looked up player's when <see cref="Id"/> is 0.</summary>
[Serializable, NetSerializable]
public sealed class CMULoadoutAdminSelectMsg(int id, string category, string name) : EuiMessageBase
{
    public readonly int Id = id;
    public readonly string Category = category;
    public readonly string Name = name;
}

/// <summary>Takes a public loadout down. Its owner keeps their saved one.</summary>
[Serializable, NetSerializable]
public sealed class CMULoadoutAdminRemoveMsg(int id) : EuiMessageBase
{
    public readonly int Id = id;
}

/// <summary>Stops a player sharing loadouts for the rest of the round, or lets them again.</summary>
[Serializable, NetSerializable]
public sealed class CMULoadoutAdminBlockMsg(CMULoadoutAdminPlayer player, bool blocked) : EuiMessageBase
{
    public readonly CMULoadoutAdminPlayer Player = player;
    public readonly bool Blocked = blocked;
}

/// <summary>The loadout asked for with <see cref="CMULoadoutAdminSelectMsg"/>.</summary>
[Serializable, NetSerializable]
public sealed class CMULoadoutAdminViewMsg(CMUSavedLoadout loadout, string owner) : EuiMessageBase
{
    public readonly CMUSavedLoadout Loadout = loadout;
    public readonly string Owner = owner;
}
