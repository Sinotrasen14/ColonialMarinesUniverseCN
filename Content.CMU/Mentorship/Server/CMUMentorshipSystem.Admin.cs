using System.Linq;
using Content.Shared.CMU14.Mentorship;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server.CMU14.Mentorship;

/// <summary>What came of an admin pairing two players. The names are used in localization.</summary>
public enum CMUMentorBindResult : byte
{
    Bound,
    SamePlayer,
    AlreadyPaired,
    Offline,
    /// <summary>One of them is dead, a ghost, in the lobby, or neither a xeno nor govfor.</summary>
    NotPlaying,
    OtherSide,
}

public sealed partial class CMUMentorshipSystem
{
    /// <summary>Everyone signed up, mentors first.</summary>
    public List<CMUMentorEntry> GetEntries() => _signUps.OrderBy(s => s.Role).Select(GetEntry).ToList();

    private CMUMentorEntry GetEntry(SignUp signUp)
    {
        string? partner = null;
        if (TryGetBinding(signUp.User, out var binding))
        {
            var other = Partner(binding, signUp.User);
            partner = GetSignedUpName(other) ??
                      (_players.TryGetSessionById(other, out var otherSession) ? otherSession.Name : other.ToString());
        }

        var types = signUp.Types;
        string? body = null;
        CMUMentorStatus status;
        if (!_players.TryGetSessionById(signUp.User, out var session) || session.Status == SessionStatus.Disconnected)
        {
            status = CMUMentorStatus.Offline;
        }
        else if (session.AttachedEntity is not { } mob)
        {
            status = CMUMentorStatus.Lobby;
        }
        else
        {
            body = Name(mob);
            if (Plays(session) is { } plays)
            {
                status = InPlace(session, plays.Xeno) ? CMUMentorStatus.Ready : CMUMentorStatus.Away;
                if (signUp.Role == CMUMentorRole.Apprentice)
                    types = plays.Type;
            }
            else
            {
                status = CMUMentorStatus.Out;
            }
        }

        return new CMUMentorEntry(signUp.User, signUp.Name, signUp.Role, types, status, body, partner);
    }

    /// <summary>
    ///     Breaks up a player's pair, who then aren't matched with each other again this round, and with
    ///     <paramref name="signOff"/> also takes the player off the list. False if there was nothing to do.
    /// </summary>
    public bool TryRemove(NetUserId user, bool signOff)
    {
        var bound = TryGetBinding(user, out var binding);
        if (bound)
            Separate(binding!);

        if (!signOff || _signUps.RemoveAll(s => s.User == user) == 0)
            return bound;

        if (_players.TryGetSessionById(user, out var session))
            SendState(session);
        Tell(user, "cmu-mentor-signed-off");
        return true;
    }

    /// <summary>
    ///     Signs an online player up on an admin's word and looks for a partner at once. Unlike the lobby buttons, a
    ///     change of role ends the pair they are in.
    /// </summary>
    public bool TryAssign(NetUserId user, CMUMentorRole role, CMUApprenticeTypes types)
    {
        if (role == CMUMentorRole.None || !_players.TryGetSessionById(user, out var session) ||
            session.Status == SessionStatus.Disconnected)
            return false;

        var before = _signUps.Find(s => s.User == user)?.Role;
        if (!TrySignUp(session, role, types))
            return false;

        if (before != role)
        {
            if (TryGetBinding(user, out var binding))
                Unbind(binding);
            Tell(user, role == CMUMentorRole.Mentor ? "cmu-mentor-assigned-mentor" : "cmu-mentor-assigned-apprentice");
        }

        _checks[user] = _timing.CurTime;
        return true;
    }

    /// <summary>
    ///     Pairs two players on an admin's word, wherever they are, even if they were separated this round. Signs them
    ///     up if need be, and ends the pairs they are in.
    /// </summary>
    public CMUMentorBindResult TryBind(NetUserId mentor, NetUserId apprentice)
    {
        if (mentor == apprentice)
            return CMUMentorBindResult.SamePlayer;

        if (TryGetBinding(mentor, out var current) && current.Mentor == mentor && current.Apprentice == apprentice)
            return CMUMentorBindResult.AlreadyPaired;

        if (!_players.TryGetSessionById(mentor, out var mentorSession) || mentorSession.Status == SessionStatus.Disconnected ||
            !_players.TryGetSessionById(apprentice, out var apprenticeSession) || apprenticeSession.Status == SessionStatus.Disconnected)
            return CMUMentorBindResult.Offline;

        if (Plays(mentorSession) is not { } mentorPlays || Plays(apprenticeSession) is not { } apprenticePlays)
            return CMUMentorBindResult.NotPlaying;

        // They are shown where the other is.
        if (mentorPlays.Xeno != apprenticePlays.Xeno)
            return CMUMentorBindResult.OtherSide;

        foreach (var user in new[] { mentor, apprentice })
        {
            if (TryGetBinding(user, out var old))
                Unbind(old);
        }

        var type = CMUMentorMatcher.Narrowest(apprenticePlays.Type);
        if (_signUps.Find(s => s.User == mentor)?.Role != CMUMentorRole.Mentor)
            TrySignUp(mentorSession, CMUMentorRole.Mentor, type == CMUApprenticeTypes.None ? CMUApprenticeTypes.All : type);
        if (_signUps.Find(s => s.User == apprentice)?.Role != CMUMentorRole.Apprentice)
            TrySignUp(apprenticeSession, CMUMentorRole.Apprentice, CMUApprenticeTypes.None);

        _separated.Remove((mentor, apprentice));
        Bind(new CMUMentorBinding(mentor, apprentice, type));
        return CMUMentorBindResult.Bound;
    }

    public string? GetSignedUpName(NetUserId user) => _signUps.Find(s => s.User == user)?.Name;
}
