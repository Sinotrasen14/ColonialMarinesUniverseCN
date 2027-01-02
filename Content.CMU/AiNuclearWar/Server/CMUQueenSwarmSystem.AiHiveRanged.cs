using System.Linq;
using System.Numerics;
using Content.Shared._RMC14.Xenonids.Abduct;
using Content.Shared._RMC14.Xenonids.AcidMine;
using Content.Shared._RMC14.Xenonids.AcidShroud;
using Content.Shared._RMC14.Xenonids.Alchemist;
using Content.Shared._RMC14.Xenonids.Bombard;
using Content.Shared._RMC14.Xenonids.Eviscerate;
using Content.Shared._RMC14.Xenonids.Plasma;
using Content.Shared._RMC14.Xenonids.Projectile.Spit.Ball;
using Content.Shared._RMC14.Xenonids.Projectile.Spit.Standard;
using Content.Shared._RMC14.Xenonids.Reaper;
using Content.Shared._RMC14.Xenonids.ResinSurge;
using Content.Shared._RMC14.Xenonids.Spray;
using Content.Shared._RMC14.Xenonids.Stomp;
using Content.Shared._RMC14.Xenonids.TailLash;
using Content.Shared._RMC14.Xenonids.Venator;
using Content.Shared.DoAfter;
using Robust.Shared.Map;

namespace Content.Server.CMU14.Xenomorphs.Swarm;

/// <summary>
///     Makes castes of the AI hive that hurt from afar keep their distance. The sentinel does not: its spits only
///     slow and stun, so it closes in like the rest.
/// </summary>
public sealed partial class CMUQueenSwarmSystem
{
    /// <summary>Closer than this they back off.</summary>
    private const float RangedMinDistance = 3.5f;

    /// <summary>Farther than this they come closer.</summary>
    private const float RangedMaxDistance = 6;

    /// <summary>The same for the boiler, whose globs fly 10 tiles.</summary>
    private const float BombardMinDistance = 7;
    private const float BombardMaxDistance = 9.5f;
    private const float BombardRange = 10;
    private const float BombardSight = 12;

    /// <summary>At this distance, one with nowhere to go fights back with its claws.</summary>
    private const float CorneredDistance = 1.5f;

    private const float RetreatStep = 3;

    /// <summary>Directions to back off in, away from the enemy first.</summary>
    private static readonly float[] RetreatAngles = [0, MathF.PI / 4, -MathF.PI / 4, MathF.PI / 2, -MathF.PI / 2];

    /// <summary>Share of its plasma a ranged member regains each second, weeds or not.</summary>
    private const float RangedPlasmaRegen = 0.01f;

    /// <summary>The farthest a member uses any ability from.</summary>
    private float AbilityReach(EntityUid member) => IsArtillery(member) ? BombardRange : AbilityRange;

    private float SightRange(EntityUid member, CMUSwarmAgentComponent agent, float normal) =>
        agent.AttacksAllHumans && IsArtillery(member) ? MathF.Max(normal, BombardSight) : normal;

    /// <summary>Whether it bombards. The sapper is made from the boiler, but lays mines instead.</summary>
    private bool IsArtillery(EntityUid member) => HasComp<XenoBombardComponent>(member) && !HasComp<XenoAcidMineComponent>(member);

    /// <summary>Whether it fights from afar. Strains keep what their caste spits with, even when they no longer can.</summary>
    private bool IsRanged(EntityUid member) =>
        HasComp<XenoBombardComponent>(member) || HasComp<XenoVenatorComponent>(member) ||
        HasComp<XenoSpitComponent>(member) && _rmcActions.GetActionsWithEvent<XenoSpitActionEvent>(member).Any();

    /// <returns>False to fight up close.</returns>
    private bool TryKeepDistance(EntityUid member, CMUSwarmAgentComponent agent, EntityUid enemy,
        Dictionary<EntityUid, TimeSpan> sightings)
    {
        agent.RangedTarget = null;
        if (!agent.AttacksAllHumans || !IsRanged(member) || !HasSpitPlasma(member))
            return false;

        var from = _transform.GetMapCoordinates(member);
        var to = _transform.GetMapCoordinates(enemy);
        if (from.MapId != to.MapId)
            return false;

        var distance = (to.Position - from.Position).Length();
        var (min, max) = IsArtillery(member)
            ? (BombardMinDistance, BombardMaxDistance)
            : (RangedMinDistance, RangedMaxDistance);
        EntityCoordinates? retreat = null;
        var casting = IsCasting(member);
        if (!casting && distance < min)
        {
            retreat = FindRetreat(member, from, to);
            if (retreat == null && distance <= CorneredDistance)
                return false;
        }

        ClawInPassing(member, agent, sightings);
        agent.RangedTarget = enemy;
        agent.RangedUntil = _timing.CurTime + TimeSpan.FromSeconds(1.5);

        if (casting)
            _steering.Unregister(member);
        else if (retreat is { } spot)
            SteerTo(member, spot, 0.5f);
        else if (distance > max || !_interaction.InRangeUnobstructed(member, enemy, AbilityReach(member)))
            MoveTo(member, new EntityCoordinates(enemy, Vector2.Zero), 0.2f);
        else
            _steering.Unregister(member);

        return true;
    }

    private EntityCoordinates? FindRetreat(EntityUid member, MapCoordinates from, MapCoordinates enemy, float step = RetreatStep)
    {
        var xform = Transform(member);
        if ((xform.GridUid ?? xform.MapUid) is not { } parent)
            return null;

        var away = from.Position - enemy.Position;
        away = away.LengthSquared() < 0.01f ? Vector2.UnitX : Vector2.Normalize(away);
        foreach (var angle in RetreatAngles)
        {
            var spot = new MapCoordinates(from.Position + new Angle(angle).RotateVec(away) * step, from.MapId);
            var coordinates = _transform.ToCoordinates(parent, spot);
            if (HasFloor(coordinates) && _interaction.InRangeUnobstructed(from, spot, step + 0.5f))
                return coordinates;
        }

        return null;
    }

    private bool HasSpitPlasma(EntityUid member)
    {
        if (!TryComp(member, out XenoPlasmaComponent? plasma))
            return false;

        if (TryComp(member, out XenoAcidMineComponent? mine))
            return _plasma.HasPlasma((member, plasma), mine.PlasmaCost);

        return TryComp(member, out XenoSpitComponent? spit) && _plasma.HasPlasma((member, plasma), spit.PlasmaCost) ||
               TryComp(member, out XenoBombardComponent? bombard) && _plasma.HasPlasma((member, plasma), bombard.PlasmaCost);
    }

    /// <summary>Whether it is preparing an attack that moving would interrupt.</summary>
    private bool IsCasting(EntityUid member) => IsPreparing(member, ev =>
        ev is XenoSprayAcidDoAfter or XenoAcidBallDoAfterEvent or XenoBombardDoAfterEvent || HoldsStill(ev));

    /// <summary>The same for what it finishes whatever happens, since most of it is done within a second.</summary>
    private bool IsHoldingStill(EntityUid member) => IsPreparing(member, HoldsStill);

    private static bool HoldsStill(DoAfterEvent ev) => ev is XenoAcidShroudDoAfterEvent or XenoEviscerateDoAfterEvent or
        XenoStompDoAfterEvent or XenoTailLashDoAfterEvent or XenoAbductDoAfterEvent or XenoFleshBloomDoAfterEvent or
        XenoProduceChemicalDoAfterEvent or ResinSurgeStickyResinDoafter;

    private bool IsPreparing(EntityUid member, Func<DoAfterEvent, bool> matches)
    {
        if (!TryComp(member, out DoAfterComponent? afters))
            return false;

        foreach (var after in afters.DoAfters.Values)
        {
            if (matches(after.Args.Event) && _doAfter.IsRunning(after.Id))
                return true;
        }

        return false;
    }

    private void RegenRangedPlasma(EntityUid member)
    {
        // Away from weeds they would spit a few times and never again. This runs with the abilities, twice a second.
        if (IsRanged(member) && TryComp(member, out XenoPlasmaComponent? plasma))
            _plasma.RegenPlasma((member, plasma), plasma.MaxPlasma * RangedPlasmaRegen / 2);
    }
}
