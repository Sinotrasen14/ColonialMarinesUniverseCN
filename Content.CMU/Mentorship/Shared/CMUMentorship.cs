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
public enum CMUApprenticeTypes : ushort
{
    None = 0,
    Xeno = 1 << 0,
    Rifleman = 1 << 1,
    CombatTech = 1 << 2,
    Corpsman = 1 << 3,
    DroneOperator = 1 << 4,
    MortarOperator = 1 << 5,
    RadioOperator = 1 << 6,
    /// <summary>The commander, executive officer, staff and intelligence officers, and everyone in <see cref="Flight"/>.</summary>
    Command = 1 << 7,
    /// <summary>The chief medical officer, doctors and nurses.</summary>
    Medical = 1 << 8,
    /// <summary>Pilots, weapons officers and dropship crew chiefs. They are part of <see cref="Command"/> too.</summary>
    Flight = 1 << 9,
    /// <summary>Only taught by someone who plays a job of the same group.</summary>
    Groups = Command | Medical | Flight,
    All = Xeno | Rifleman | CombatTech | Corpsman | DroneOperator | MortarOperator | RadioOperator | Groups,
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
    ///     there is any. In a group, the mentor has to play a job of that group. Nobody gets more than one, and
    ///     separated pairs are not made again.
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
                if (free[i].User == apprentice.User || !CanTeach(free[i], apprentice) ||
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

            bindings.Add(new CMUMentorBinding(free[best].User, apprentice.User, Narrowest(apprentice.Plays)));
            free.RemoveAt(best);
        }

        return bindings;
    }

    private static bool CanTeach(CMUMentorCandidate mentor, CMUApprenticeCandidate apprentice)
    {
        var types = mentor.Teaches & apprentice.Plays;
        return (types & (mentor.Plays | ~CMUApprenticeTypes.Groups)) != 0;
    }

    /// <summary>Those in the flight group are in the command group too, but are best described by the former.</summary>
    private static CMUApprenticeTypes Narrowest(CMUApprenticeTypes plays) =>
        (plays & CMUApprenticeTypes.Flight) != 0 ? CMUApprenticeTypes.Flight : plays;
}
