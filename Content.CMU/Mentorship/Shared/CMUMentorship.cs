using System.Linq;
using Robust.Shared.Network;
using Robust.Shared.Serialization;

namespace Content.Shared.CMU14.Mentorship;

[Serializable, NetSerializable]
public enum CMUMentorRole : byte
{
    None,
    Mentor,
    Apprentice,
}

/// <summary>What an apprentice plays, and which of these a mentor teaches.</summary>
[Flags, Serializable, NetSerializable]
public enum CMUApprenticeTypes : byte
{
    None = 0,
    Xeno = 1 << 0,
    Rifleman = 1 << 1,
    CombatTech = 1 << 2,
    Corpsman = 1 << 3,
    All = Xeno | Rifleman | CombatTech | Corpsman,
}

/// <summary>A player signs up from the lobby, changes what they teach, or signs off.</summary>
[Serializable, NetSerializable]
public sealed class CMUMentorSignUpRequest(CMUMentorRole role, CMUApprenticeTypes types) : EntityEventArgs
{
    public readonly CMUMentorRole Role = role;
    public readonly CMUApprenticeTypes Types = types;
}

/// <summary>Tells a client what it is signed up as.</summary>
[Serializable, NetSerializable]
public sealed class CMUMentorStateEvent(CMUMentorRole role, CMUApprenticeTypes types) : EntityEventArgs
{
    public readonly CMUMentorRole Role = role;
    public readonly CMUApprenticeTypes Types = types;
}

/// <param name="Teaches">What the mentor accepts.</param>
/// <param name="Plays">What the mentor plays now, if any of the types.</param>
public readonly record struct CMUMentorCandidate(NetUserId User, CMUApprenticeTypes Teaches, CMUApprenticeTypes Plays);

public readonly record struct CMUApprenticeCandidate(NetUserId User, CMUApprenticeTypes Plays);

public sealed record CMUMentorBinding(NetUserId Mentor, NetUserId Apprentice, CMUApprenticeTypes Type);

public static class CMUMentorMatcher
{
    /// <summary>
    ///     Gives each apprentice, in order, the first mentor left who teaches what they play, one who plays it too if
    ///     there is any. Nobody gets more than one, and separated pairs are not made again.
    /// </summary>
    public static List<CMUMentorBinding> Match(IEnumerable<CMUMentorCandidate> mentors,
        IEnumerable<CMUApprenticeCandidate> apprentices,
        HashSet<(NetUserId Mentor, NetUserId Apprentice)>? separated = null)
    {
        var free = mentors.ToList();
        var bindings = new List<CMUMentorBinding>();
        foreach (var apprentice in apprentices)
        {
            if (apprentice.Plays == CMUApprenticeTypes.None)
                continue;

            var best = -1;
            for (var i = 0; i < free.Count; i++)
            {
                if (free[i].User == apprentice.User || (free[i].Teaches & apprentice.Plays) == 0 ||
                    separated?.Contains((free[i].User, apprentice.User)) == true)
                    continue;

                if (free[i].Plays == apprentice.Plays)
                {
                    best = i;
                    break;
                }

                if (best == -1)
                    best = i;
            }

            if (best == -1)
                continue;

            bindings.Add(new CMUMentorBinding(free[best].User, apprentice.User, apprentice.Plays));
            free.RemoveAt(best);
        }

        return bindings;
    }
}
