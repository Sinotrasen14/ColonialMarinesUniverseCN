using System.Numerics;
using Content.Server._RMC14.Mortar;
using Content.Shared._RMC14.Marines.Skills;
using Content.Shared._RMC14.Mortar;
using Content.Shared._RMC14.Vehicle;
using Content.Shared._RMC14.Vehicle.Viewport;
using Content.Shared.Actions;
using Content.Shared.CMU14.ArmoredWarfare;
using Content.Shared.CMU14.ZLevels.Ordnance;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server.CMU14.ArmoredWarfare;

public sealed partial class ArmoredCommanderSupportSystem : EntitySystem
{
    [Dependency] private ArmoredWarfareSystem _armored = default!;
    [Dependency] private SkillsSystem _skills = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private VehicleSystem _vehicles = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private CMUTopDownOrdnanceSystem _ordnance = default!;
    [Dependency] private MortarSystem _mortar = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IGameTiming _timing = default!;

    private static readonly EntProtoId<SkillDefinitionComponent> CommanderSkill = "CMUSkillTankCommander";
    private static readonly EntProtoId ArtilleryAction = "CMUActionCommanderArtillery";
    private static readonly EntProtoId IlluminationAction = "CMUActionCommanderIllumination";
    private static readonly EntProtoId SmokeAction = "CMUActionCommanderSmoke";
    private static readonly EntProtoId ArtilleryShell = "RMCMortarShellHE";
    private static readonly EntProtoId IlluminationShell = "RMCMortarShellFlare";
    private static readonly EntProtoId SmokeShell = "CMUCommanderMortarShellSmoke";
    // Use the same cloud as the standard M47 smoke grenade.
    private static readonly EntProtoId Smoke = "CMUSmokeGrenade";
    private TimeSpan _nextUpdate;

    public override void Initialize()
    {
        SubscribeLocalEvent<CMUCommanderSupportComponent, CommanderSupportActionEvent>(OnSupport);
        SubscribeLocalEvent<CMUCommanderSupportComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<CMUCommanderSmokeShellComponent, MortarShellLandEvent>(OnSmokeLanded);
        SubscribeLocalEvent<MapRemovedEvent>(OnMapRemoved);
    }

    public override void Update(float frameTime)
    {
        var now = _timing.CurTime;
        if (now < _nextUpdate)
            return;

        _nextUpdate = now + TimeSpan.FromSeconds(0.25);
        var active = _armored.ActiveRule() != null;
        if (active)
        {
            var players = EntityQueryEnumerator<ActorComponent, SkillsComponent>();
            while (players.MoveNext(out var uid, out _, out var skills))
            {
                if (!_skills.HasSkill((uid, skills), CommanderSkill, 1) || HasComp<CMUCommanderSupportComponent>(uid))
                    continue;

                var support = AddComp<CMUCommanderSupportComponent>(uid);
                support.NextRecovery = now + CommanderSupportRules.RecoveryInterval;
                _actions.AddAction(uid, ref support.ArtilleryAction, ArtilleryAction);
                _actions.AddAction(uid, ref support.IlluminationAction, IlluminationAction);
                _actions.AddAction(uid, ref support.SmokeAction, SmokeAction);
            }
        }

        var commanders = EntityQueryEnumerator<CMUCommanderSupportComponent>();
        while (commanders.MoveNext(out var uid, out var support))
        {
            if (!active || !_skills.HasSkill(uid, CommanderSkill, 1))
            {
                RemCompDeferred<CMUCommanderSupportComponent>(uid);
                continue;
            }

            if (support.Points < CommanderSupportRules.MaxPoints && now >= support.NextRecovery)
            {
                var elapsed = 1 + (int) ((now - support.NextRecovery) / CommanderSupportRules.RecoveryInterval);
                support.Points = Math.Min(CommanderSupportRules.MaxPoints, support.Points + elapsed);
                support.NextRecovery += CommanderSupportRules.RecoveryInterval * elapsed;
                Dirty(uid, support);
            }

            var vehicle = GetObservationVehicle(uid);
            if (support.ObservationVehicle != vehicle)
            {
                support.ObservationVehicle = vehicle;
                Dirty(uid, support);
            }

            UpdateActions(support);
        }
    }

    private EntityUid? GetObservationVehicle(EntityUid uid)
    {
        if (_mobState.IsIncapacitated(uid) || !TryComp(uid, out CMUArmoredCrewViewComponent? view) ||
            view.Vehicle is not { } vehicle || !Exists(vehicle) ||
            !TryComp(uid, out EyeComponent? eye) || eye.Target != vehicle ||
            !TryComp(uid, out VehicleViewportUserComponent? viewport) ||
            !HasComp<VehicleViewportComponent>(viewport.Source) ||
            !_vehicles.TryGetVehicleFromInterior(uid, out var interior) || interior != vehicle)
            return null;

        return vehicle;
    }

    private void UpdateActions(CMUCommanderSupportComponent support)
    {
        var observing = support.ObservationVehicle != null;
        _actions.SetEnabled(support.ArtilleryAction, observing && support.Points >= CommanderSupportRules.Cost(CommanderSupportKind.Artillery));
        _actions.SetEnabled(support.IlluminationAction, observing && support.Points >= CommanderSupportRules.Cost(CommanderSupportKind.Illumination));
        _actions.SetEnabled(support.SmokeAction, observing && support.Points >= CommanderSupportRules.Cost(CommanderSupportKind.Smoke));
    }

    private void OnSupport(Entity<CMUCommanderSupportComponent> ent, ref CommanderSupportActionEvent args)
    {
        if (args.Handled || args.Performer != ent.Owner || _armored.ActiveRule() == null ||
            !_skills.HasSkill(ent.Owner, CommanderSkill, 1) || GetObservationVehicle(ent.Owner) is not { } vehicle ||
            !args.Target.IsValid(EntityManager))
            return;

        var cost = CommanderSupportRules.Cost(args.Kind);
        if (ent.Comp.Points < cost)
            return;

        var target = _transform.ToMapCoordinates(args.Target);
        if (target.MapId != Transform(vehicle).MapID ||
            !_ordnance.TryResolveImpactColumn(target, CMUTopDownOrdnanceKind.Mortar, out var result) ||
            result.FirstImpact is not { } impact)
        {
            _popup.PopupEntity(Loc.GetString("cmu-armored-support-invalid-target"), ent, ent);
            return;
        }

        var shell = args.Kind switch
        {
            CommanderSupportKind.Artillery => ArtilleryShell,
            CommanderSupportKind.Illumination => IlluminationShell,
            _ => SmokeShell,
        };
        var count = args.Kind == CommanderSupportKind.Artillery ? 2 : 1;
        var impacts = args.Kind == CommanderSupportKind.Artillery
            ? GetArtilleryImpacts(target)
            : new List<MapCoordinates> { impact.Coordinates };
        if (impacts.Count == 0)
        {
            _popup.PopupEntity(Loc.GetString("cmu-armored-support-invalid-target"), ent, ent);
            return;
        }

        if (ent.Comp.Points == CommanderSupportRules.MaxPoints)
            ent.Comp.NextRecovery = _timing.CurTime + CommanderSupportRules.RecoveryInterval;
        ent.Comp.Points -= cost;
        Dirty(ent);
        UpdateActions(ent.Comp);
        args.Handled = true;

        for (var i = 0; i < count; i++)
            _mortar.QueueCommanderSupportShell(ent.Owner, shell, _random.Pick(impacts), TimeSpan.FromSeconds(i * 2));

        _popup.PopupEntity(Loc.GetString("cmu-armored-support-called"), ent, ent);
    }

    private List<MapCoordinates> GetArtilleryImpacts(MapCoordinates target)
    {
        var impacts = new List<MapCoordinates>();
        const int spread = CommanderSupportRules.ArtillerySpread;
        for (var x = -spread; x <= spread; x++)
        {
            for (var y = -spread; y <= spread; y++)
            {
                if (x == 0 && y == 0)
                    continue;

                var scattered = new MapCoordinates(target.Position + new Vector2(x, y), target.MapId);
                if (_ordnance.TryResolveImpactColumn(scattered, CMUTopDownOrdnanceKind.Mortar, out var result) &&
                    result.FirstImpact is { } impact)
                    impacts.Add(impact.Coordinates);
            }
        }

        return impacts;
    }

    private void OnSmokeLanded(Entity<CMUCommanderSmokeShellComponent> ent, ref MortarShellLandEvent args)
    {
        SpawnAtPosition(Smoke, args.Coordinates);
    }

    private void OnMapRemoved(MapRemovedEvent args)
    {
        var shells = EntityQueryEnumerator<CMUCommanderSupportShellComponent>();
        while (shells.MoveNext(out var uid, out var shell))
        {
            if (shell.TargetMap == args.MapId)
                QueueDel(uid);
        }
    }

    private void OnShutdown(Entity<CMUCommanderSupportComponent> ent, ref ComponentShutdown args)
    {
        foreach (var action in new[] { ent.Comp.ArtilleryAction, ent.Comp.IlluminationAction, ent.Comp.SmokeAction })
        {
            if (action is not { } uid)
                continue;

            _actions.RemoveAction(ent.Owner, uid);
            QueueDel(uid);
        }
    }
}
