using Content.Server.CMU14.Threats;
using Content.Server.GameTicking;
using Content.Server.GameTicking.Rules;
using Content.Shared.GameTicking;
using Content.Shared.Preferences;
using Robust.Server.Player;
using Robust.Shared.Network;

namespace Content.Server.CMU14.NuclearWar;

/// <summary>Delays the lobby countdown while no ready player can take a xeno seat.</summary>
[RegisterComponent, Access(typeof(CMURequireXenoRuleSystem))]
public sealed partial class CMURequireXenoRuleComponent : Component
{
    [DataField]
    public TimeSpan Delay = TimeSpan.FromMinutes(1);
}

/// <summary>Raised when the lobby countdown runs out. Setting a delay keeps the lobby open that much longer.</summary>
[ByRefEvent]
public record struct CMURoundCountdownEndedEvent(TimeSpan? Delay);

public sealed partial class CMURequireXenoRuleSystem : GameRuleSystem<CMURequireXenoRuleComponent>
{
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private ThreatVoteSystem _threatVote = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<CMURoundCountdownEndedEvent>(OnCountdownEnded);
    }

    private void OnCountdownEnded(ref CMURoundCountdownEndedEvent ev)
    {
        // The rule is only added at this point; it starts with the round.
        var query = QueryAllRules();
        if (ev.Delay != null || !query.MoveNext(out _, out var rule, out _))
            return;

        var ready = new Dictionary<NetUserId, HumanoidCharacterProfile>();
        foreach (var (user, status) in GameTicker.PlayerGameStatuses)
        {
            if (status == PlayerGameStatus.ReadyToPlay && _players.TryGetSessionById(user, out var session))
                ready[user] = GameTicker.GetPlayerProfile(session);
        }

        if (!_threatVote.LacksVolunteers(ready))
            return;

        ev.Delay = rule.Delay;
        ChatManager.DispatchServerAnnouncement(Loc.GetString("cmu-require-xeno-delay"));
    }
}
