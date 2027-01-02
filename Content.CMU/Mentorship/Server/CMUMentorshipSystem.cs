using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Server._RMC14.Dropship;
using Content.Server.Administration.Logs;
using Content.Server.Chat.Managers;
using Content.Server.CMU14.Threats.Rules;
using Content.Server.GameTicking;
using Content.Shared._RMC14.Rules;
using Content.Shared._RMC14.Xenonids;
using Content.Shared._RMC14.Xenonids.Parasite;
using Content.Shared.CMU14.Mentorship;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.Mind;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC.Components;
using Content.Shared.Roles.Jobs;
using Robust.Server.Player;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server.CMU14.Mentorship;

/// <summary>Raised broadcast when a mentor and an apprentice are paired for the round.</summary>
[ByRefEvent]
public readonly record struct CMUMentorBoundEvent(CMUMentorBinding Binding);

/// <summary>Raised broadcast when a pair is broken up before the round ends.</summary>
[ByRefEvent]
public readonly record struct CMUMentorUnboundEvent(CMUMentorBinding Binding);

/// <summary>
///     Players sign up as mentors or apprentices in the lobby, until they sign off or the server restarts. Whenever one
///     of them joins the game, the unpaired apprentices of that side are matched with its free mentors: aboard the
///     govfor ship for govfor, on the planet for xenos. Pairs last for the round.
/// </summary>
public sealed partial class CMUMentorshipSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private DropshipSystem _dropship = default!;
    [Dependency] private SharedJobSystem _jobs = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private RMCPlanetSystem _planet = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IGameTiming _timing = default!;

    /// <summary>Leaves a new body time to get its job, faction and place.</summary>
    private static readonly TimeSpan CheckDelay = TimeSpan.FromSeconds(2);

    /// <summary>In the order they signed up.</summary>
    private readonly List<SignUp> _signUps = new();
    private readonly List<CMUMentorBinding> _bindings = new();
    private readonly Dictionary<NetUserId, TimeSpan> _checks = new();
    /// <summary>Pairs broken up this round. Only an admin can pair them again.</summary>
    private readonly HashSet<(NetUserId Mentor, NetUserId Apprentice)> _separated = new();

    private sealed record SignUp(NetUserId User, string Name, CMUMentorRole Role, CMUApprenticeTypes Types);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<CMUMentorSignUpRequest>(OnSignUp);
        SubscribeLocalEvent<PlayerJoinedLobbyEvent>(OnJoinedLobby);
        SubscribeLocalEvent<PlayerAttachedEvent>(OnPlayerAttached);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
        InitializeBound();
        InitializeChat();
    }

    public bool TryGetBinding(NetUserId user, [NotNullWhen(true)] out CMUMentorBinding? binding)
    {
        binding = _bindings.Find(b => b.Mentor == user || b.Apprentice == user);
        return binding != null;
    }

    private void OnRoundRestart(RoundRestartCleanupEvent ev)
    {
        _bindings.Clear();
        _checks.Clear();
        _separated.Clear();
        _bodies.Clear();
        ClearChats();
    }

    private void OnJoinedLobby(PlayerJoinedLobbyEvent ev) => SendState(ev.PlayerSession);

    private void SendState(ICommonSession session)
    {
        var signUp = _signUps.Find(s => s.User == session.UserId);
        RaiseNetworkEvent(new CMUMentorStateEvent(signUp?.Role ?? CMUMentorRole.None,
            signUp?.Types ?? CMUApprenticeTypes.None), session);
    }

    private void OnSignUp(CMUMentorSignUpRequest msg, EntitySessionEventArgs args) =>
        TrySignUp(args.SenderSession, msg.Role, msg.Types);

    /// <returns>False if the request makes no sense, such as a mentor who teaches nothing.</returns>
    private bool TrySignUp(ICommonSession session, CMUMentorRole role, CMUApprenticeTypes types)
    {
        var user = session.UserId;
        types = role == CMUMentorRole.Mentor ? types & CMUApprenticeTypes.All : CMUApprenticeTypes.None;
        if (!Enum.IsDefined(role) || role == CMUMentorRole.Mentor && types == CMUApprenticeTypes.None)
            return false;

        var index = _signUps.FindIndex(s => s.User == user);
        if (index != -1 && _signUps[index].Role == role)
        {
            // Changing what they teach keeps a mentor's place.
            _signUps[index] = _signUps[index] with { Types = types };
        }
        else
        {
            if (index != -1)
                _signUps.RemoveAt(index);
            // A pair they are in stays: ending it takes both players or an admin.
            if (role != CMUMentorRole.None)
                _signUps.Add(new SignUp(user, session.Name, role, types));
        }

        SendState(session);
        return true;
    }

    /// <summary>Joining the round, a larva or a new caste all attach the player to another body.</summary>
    private void OnPlayerAttached(PlayerAttachedEvent args)
    {
        if (_signUps.Exists(s => s.User == args.Player.UserId))
            _checks[args.Player.UserId] = _timing.CurTime + CheckDelay;

        // They may have become a ghost, or stopped being one.
        RefreshChat(args.Player.UserId);
    }

    public override void Update(float frameTime)
    {
        var now = _timing.CurTime;
        UpdateBound(now);
        if (_checks.Count == 0)
            return;

        foreach (var user in _checks.Where(c => c.Value <= now).Select(c => c.Key).ToArray())
        {
            _checks.Remove(user);
            if (_players.TryGetSessionById(user, out var session) && Plays(session) is { } plays && InPlace(session, plays.Xeno))
                MatchSide(plays.Xeno);
        }
    }

    private void MatchSide(bool xeno)
    {
        foreach (var binding in _bindings.Where(IsStale).ToArray())
        {
            Unbind(binding);
        }

        var mentors = new List<CMUMentorCandidate>();
        var apprentices = new List<CMUApprenticeCandidate>();
        foreach (var signUp in _signUps)
        {
            if (TryGetBinding(signUp.User, out _) || !_players.TryGetSessionById(signUp.User, out var session) ||
                Plays(session) is not { } plays || plays.Xeno != xeno || !InPlace(session, xeno))
                continue;

            if (signUp.Role == CMUMentorRole.Mentor)
                mentors.Add(new CMUMentorCandidate(signUp.User, signUp.Types, plays.Type));
            else
                apprentices.Add(new CMUApprenticeCandidate(signUp.User, plays.Type));
        }

        foreach (var binding in CMUMentorMatcher.Match(mentors, apprentices, _separated))
        {
            Bind(binding);
        }
    }

    private void Bind(CMUMentorBinding binding)
    {
        _bindings.Add(binding);
        var type = Loc.GetString("cmu-mentor-type-" + binding.Type);
        TellBound(binding.Mentor, binding.Apprentice, "cmu-mentor-bound-mentor", type);
        TellBound(binding.Apprentice, binding.Mentor, "cmu-mentor-bound-apprentice", type);
        _adminLog.Add(LogType.Action, LogImpact.Low,
            $"Mentor {BodyName(binding.Mentor)} was paired with apprentice {BodyName(binding.Apprentice)} ({binding.Type})");

        var ev = new CMUMentorBoundEvent(binding);
        RaiseLocalEvent(ref ev);
    }

    private void Unbind(CMUMentorBinding binding)
    {
        _bindings.Remove(binding);
        EndChat(binding);
        ClearBody(binding.Mentor);
        ClearBody(binding.Apprentice);
        Tell(binding.Mentor, "cmu-mentor-unbound");
        Tell(binding.Apprentice, "cmu-mentor-unbound");

        var ev = new CMUMentorUnboundEvent(binding);
        RaiseLocalEvent(ref ev);
    }

    /// <summary>One of the two left the server or changed sides.</summary>
    private bool IsStale(CMUMentorBinding binding)
    {
        return Left(binding.Mentor) || Left(binding.Apprentice) || ChangedSide(binding);

        bool Left(NetUserId user) =>
            !_players.TryGetSessionById(user, out var session) || session.Status == SessionStatus.Disconnected;
    }

    /// <summary>One of the two now plays for the other side. The dead may still be revived.</summary>
    private bool ChangedSide(CMUMentorBinding binding)
    {
        var xeno = binding.Type == CMUApprenticeTypes.Xeno;
        return Changed(binding.Mentor) || Changed(binding.Apprentice);

        bool Changed(NetUserId user) =>
            _players.TryGetSessionById(user, out var session) && Plays(session) is { } plays && plays.Xeno != xeno;
    }

    /// <summary>The side and type of the player's living body, or null if it is neither a xeno nor govfor.</summary>
    private (bool Xeno, CMUApprenticeTypes Type)? Plays(ICommonSession session)
    {
        if (session.AttachedEntity is not { } mob || _mobState.IsDead(mob))
            return null;

        if (HasComp<XenoComponent>(mob))
            return HasComp<XenoParasiteComponent>(mob) ? null : (true, CMUApprenticeTypes.Xeno);

        if (!TryComp(mob, out NpcFactionMemberComponent? faction) || !ThreatRuleHelper.HasFaction(faction, "govfor"))
            return null;

        var role = _mind.TryGetMind(mob, out var mind, out _) && _jobs.MindTryGetJob(mind, out var job) ? job.RoundRole : null;
        return (false, role switch
        {
            "SquadRifleman" => CMUApprenticeTypes.Rifleman,
            "SquadCombatTech" => CMUApprenticeTypes.CombatTech,
            "PlatoonCorpsman" => CMUApprenticeTypes.Corpsman,
            "DroneOperator" => CMUApprenticeTypes.DroneOperator,
            "MortarOperator" => CMUApprenticeTypes.MortarOperator,
            "RadioTelephoneOperator" => CMUApprenticeTypes.RadioOperator,
            "PlatoonCommander" or "ExecutiveOfficer" or "JuniorOfficer" or "IntelOfficer" => CMUApprenticeTypes.Command,
            "CMO" or "MilitaryDoctor" or "Nurse" => CMUApprenticeTypes.Medical,
            // Gunship and fighter crews share the round role of the transport pilot.
            "DropshipPilot" or "DropshipCrewChief" => CMUApprenticeTypes.Flight | CMUApprenticeTypes.Command,
            _ => CMUApprenticeTypes.None,
        });
    }

    private bool InPlace(ICommonSession session, bool xeno)
    {
        if (session.AttachedEntity is not { } mob)
            return false;

        var onPlanet = _planet.IsOnPlanetLevel(Transform(mob));
        return xeno
            ? onPlanet
            : !onPlanet && string.Equals(_dropship.GetCarrierFaction(mob), "govfor", StringComparison.OrdinalIgnoreCase);
    }

    private string BodyName(NetUserId user) =>
        !_players.TryGetSessionById(user, out var session) ? user.ToString()
            : session.AttachedEntity is { } mob ? Name(mob) : session.Name;

    private void Tell(NetUserId user, string message, params (string, object)[] args)
    {
        if (_players.TryGetSessionById(user, out var session))
            _chat.DispatchServerMessage(session, Loc.GetString(message, args));
    }
}
