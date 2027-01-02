using Content.Shared.Eui;
using Robust.Shared.Network;
using Robust.Shared.Serialization;

namespace Content.Shared.CMU14.Mentorship;

[Serializable, NetSerializable]
public enum CMUMentorStatus : byte
{
    Offline,
    Lobby,
    /// <summary>Dead, a ghost, or neither a xeno nor govfor.</summary>
    Out,
    /// <summary>Playing, but not where pairs are made.</summary>
    Away,
    Ready,
}

/// <param name="Types">What a mentor teaches, or what an apprentice plays now.</param>
/// <param name="Body">The name of the body they play, if any.</param>
/// <param name="Partner">Who they are paired with, if anyone.</param>
[Serializable, NetSerializable]
public readonly record struct CMUMentorEntry(NetUserId User, string Name, CMUMentorRole Role, CMUApprenticeTypes Types,
    CMUMentorStatus Status, string? Body, string? Partner);

[Serializable, NetSerializable]
public sealed class CMUMentorshipEuiState(List<CMUMentorEntry> entries) : EuiStateBase
{
    public readonly List<CMUMentorEntry> Entries = entries;
}

/// <summary>Signs a player up as a mentor or an apprentice on their behalf.</summary>
[Serializable, NetSerializable]
public sealed class CMUMentorshipAssignMsg(NetUserId user, CMUMentorRole role, CMUApprenticeTypes types) : EuiMessageBase
{
    public readonly NetUserId User = user;
    public readonly CMUMentorRole Role = role;
    public readonly CMUApprenticeTypes Types = types;
}

/// <summary>Pairs two players, even if they were separated this round.</summary>
[Serializable, NetSerializable]
public sealed class CMUMentorshipBindMsg(NetUserId mentor, NetUserId apprentice) : EuiMessageBase
{
    public readonly NetUserId Mentor = mentor;
    public readonly NetUserId Apprentice = apprentice;
}

/// <summary>Breaks up a player's pair, and with <paramref name="signOff"/> also takes them off the list.</summary>
[Serializable, NetSerializable]
public sealed class CMUMentorshipRemoveMsg(NetUserId user, bool signOff) : EuiMessageBase
{
    public readonly NetUserId User = user;
    public readonly bool SignOff = signOff;
}
