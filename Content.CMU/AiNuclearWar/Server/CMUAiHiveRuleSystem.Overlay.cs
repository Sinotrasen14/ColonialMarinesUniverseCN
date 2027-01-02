using System.Linq;
using System.Numerics;
using Content.Server.Administration.Managers;
using Content.Server.CMU14.Xenomorphs.Swarm;
using Content.Shared.Administration;
using Content.Shared.CMU14.AiNuclearWar;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Player;

namespace Content.Server.CMU14.AiNuclearWar;

/// <summary>Tells admins who ask what every AI xeno is doing.</summary>
public sealed partial class CMUAiHiveRuleSystem
{
    [Dependency] private IAdminManager _admins = default!;

    private static readonly TimeSpan OverlayInterval = TimeSpan.FromSeconds(1);

    private readonly HashSet<ICommonSession> _viewers = new();
    private TimeSpan _nextOverlay;

    /// <returns>Whether the player sees the overlay now.</returns>
    public bool ToggleOverlay(ICommonSession player)
    {
        if (_viewers.Remove(player))
        {
            RaiseNetworkEvent(new CMUAiXenoOverlayEvent(false, new List<CMUAiXenoStatus>(), new List<CMUAiSquadStatus>(), new List<CMUAiDeathStatus>()), player);
            return false;
        }

        _viewers.Add(player);
        _nextOverlay = TimeSpan.Zero;
        return true;
    }

    private void UpdateOverlay()
    {
        if (_viewers.Count == 0 || Timing.CurTime < _nextOverlay)
            return;

        _nextOverlay = Timing.CurTime + OverlayInterval;
        foreach (var viewer in _viewers.ToArray())
        {
            if (viewer.Status == SessionStatus.Disconnected)
                _viewers.Remove(viewer);
            else if (!_admins.HasAdminFlag(viewer, AdminFlags.Spawn))
                ToggleOverlay(viewer);
        }

        if (_viewers.Count == 0)
            return;

        var xenos = new List<CMUAiXenoStatus>();
        var squads = new List<CMUAiSquadStatus>();
        var query = QueryActiveRules();
        while (query.MoveNext(out _, out _, out var rule, out _))
        {
            var targets = new Dictionary<CMUSwarmOrder, EntityUid>();
            foreach (var (target, order) in rule.Hunts)
                targets[order] = target;

            foreach (var squad in rule.Squads)
            {
                if (squad.Staging != null)
                    squads.Add(new CMUAiSquadStatus(squad.Number, DescribeSquad(rule, squad), squad.StagingAt.MapId,
                        squad.StagingAt.Position, squad.TargetAt.Position));
            }

            foreach (var (xeno, role) in rule.Xenos)
            {
                string? name = null;
                if (!TerminatingOrDeleted(xeno) && _swarm.CurrentOrder(xeno) is { } order &&
                    targets.TryGetValue(order, out var target) && !TerminatingOrDeleted(target))
                    name = Name(target);
                var squad = rule.Squads.Find(other => other.Members.Contains(xeno));
                Add(xeno, rule.DiskBuilders.ContainsKey(xeno) ? "diskbuilder" : role.ToString().ToLowerInvariant(), squad == null ? name : Loc.GetString("cmu-ai-xeno-staging"), squad?.Number);
            }
        }

        foreach (var xeno in _testXenos)
            Add(xeno, _testBuilders.ContainsKey(xeno) ? "builder" : "test", null);

        var deaths = new List<CMUAiDeathStatus>();
        foreach (var pile in _swarm.DeathPiles())
        {
            var at = _xforms.ToMapCoordinates(new EntityCoordinates(pile.Grid, pile.Position));
            var left = Math.Max(0, (int) Math.Ceiling((pile.NextFade - Timing.CurTime).TotalSeconds));
            deaths.Add(new CMUAiDeathStatus(Loc.GetString("cmu-ai-xeno-deaths", ("deaths", pile.Deaths),
                ("max", CMUQueenSwarmSystem.MostDeaths), ("cost", MathF.Round(pile.Deaths * _swarm.DeathCost, 1)), ("seconds", left)),
                (float) pile.Deaths / CMUQueenSwarmSystem.MostDeaths, at.MapId, at.Position));
        }

        var ev = new CMUAiXenoOverlayEvent(true, xenos, squads, deaths);
        foreach (var viewer in _viewers)
            RaiseNetworkEvent(ev, viewer);

        void Add(EntityUid xeno, string role, string? goalName, int? squad = null)
        {
            if (TerminatingOrDeleted(xeno) || !_mobState.IsAlive(xeno))
                return;

            var text = Loc.GetString("cmu-ai-xeno-role-" + role) +
                       (squad is { } number ? " · " + Loc.GetString("cmu-ai-xeno-squad", ("number", number)) : string.Empty) +
                       " · " + _swarm.DescribeWork(xeno, goalName, out var goal);
            var at = _xforms.GetMapCoordinates(xeno);
            var shown = false;
            var position = Vector2.Zero;
            if (goal is { } to)
            {
                if (to.MapId == at.MapId)
                {
                    shown = true;
                    position = to.Position;
                    text += Loc.GetString("cmu-ai-xeno-distance", ("tiles", (int) (to.Position - at.Position).Length()));
                }
                else
                {
                    text += Loc.GetString("cmu-ai-xeno-other-floor");
                }
            }

            xenos.Add(new CMUAiXenoStatus(GetNetEntity(xeno), text, shown, position));
        }
    }
}
