using System.Numerics;
using Content.Server.GameTicking.Rules;
using Content.Shared._RMC14.Vehicle;
using Content.Shared.CMU14.Vehicle;
using Content.Shared.CMU14.ArmoredWarfare;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server.CMU14.ArmoredWarfare;

/// <summary>Settings of the Armored Warfare rule set, mounted by a host mode's preset.</summary>
[RegisterComponent]
public sealed partial class CMUArmoredWarfareRuleComponent : Component
{
    [DataField]
    public float CrewViewZoom = ArmoredRules.CrewViewZoom;

    [DataField]
    public float TurretDegreesPerSecond = ArmoredRules.TurretDegreesPerSecond;

    /// <summary>Gunner spread half-angles in degrees: normal, fully aimed, the extra while moving, and the cap.</summary>
    [DataField]
    public float NormalSpread = 4f;

    [DataField]
    public float AimSpread = 1f;

    [DataField]
    public float MovingSpread = 3f;

    [DataField]
    public float MaxSpread = 8f;

    /// <summary>Shells that use the default maximum ricochet chance.</summary>
    [DataField]
    public HashSet<EntProtoId> RicochetProjectiles = ["CMUProjectileLTBCannonAPFSDS"];

    /// <summary>Shells with their own maximum ricochet chance.</summary>
    [DataField]
    public Dictionary<EntProtoId, float> RicochetChances = new();

    /// <summary>Degrees from the plate's normal below which a hit never glances.</summary>
    [DataField]
    public float RicochetMinAngle = 60f;

    /// <summary>Degrees from the plate's normal at and beyond which the chance reaches its maximum.</summary>
    [DataField]
    public float RicochetFullAngle = 90f;

    /// <summary>Chance to glance off at <see cref="RicochetFullAngle"/> and beyond.</summary>
    [DataField]
    public float RicochetMaxChance = 0.75f;

    /// <summary>Integrity a glancing shell scrapes off the armor plating, or the hull when it has none.</summary>
    [DataField]
    public float RicochetScratch = 10f;

    /// <summary>The armor of tanks without an entry in <see cref="Hulls"/>. Placeholder values.</summary>
    [DataField]
    public ArmoredHull DefaultHull = new()
    {
        Upper = new ArmoredFaceSet
        {
            Front = new ArmoredFace { Thickness = 90, Slope = 30 },
            Side = new ArmoredFace { Thickness = 40 },
            Rear = new ArmoredFace { Thickness = 30 },
        },
        Middle = new ArmoredFaceSet
        {
            Front = new ArmoredFace { Thickness = 80, Slope = 60 },
            Side = new ArmoredFace { Thickness = 40 },
            Rear = new ArmoredFace { Thickness = 30 },
        },
        Lower = new ArmoredFaceSet
        {
            Front = new ArmoredFace { Thickness = 50, Slope = 30 },
            Side = new ArmoredFace { Thickness = 20 },
            Rear = new ArmoredFace { Thickness = 20 },
        },
    };

    /// <summary>Armor by tank prototype.</summary>
    [DataField]
    public Dictionary<EntProtoId, ArmoredHull> Hulls = new();

    /// <summary>
    ///     Thickness installed armor plating adds to each face while it holds; its slope is the face's own. Plating
    ///     covers the hull, not the turret or the running gear.
    /// </summary>
    [DataField]
    public ArmoredHull PlateThickness = new()
    {
        Middle = new ArmoredFaceSet
        {
            Front = new ArmoredFace { Thickness = 40 },
            Side = new ArmoredFace { Thickness = 20 },
            Rear = new ArmoredFace { Thickness = 10 },
        },
    };

    /// <summary>The turret's square, as a share of the hull box's shorter side, centred on the hull.</summary>
    [DataField]
    public float TurretSize = 0.6f;

    /// <summary>
    ///     The angle, in degrees, at which the turret's two front plates meet on its centre line: an obtuse nose.
    ///     Both plates take the front armor; each leans back by half of what the angle falls short of 180°.
    /// </summary>
    [DataField]
    public float TurretFrontAngle = 120f;

    /// <summary>
    ///     Penetration in millimetres by shell prototype. Shells left out are not weighed against the armor.
    ///     Placeholder values.
    /// </summary>
    [DataField]
    public Dictionary<EntProtoId, float> Penetration = new()
    {
        ["CMUProjectileLTBCannonAPFSDS"] = 230,
        ["CMUProjectileLTBCannonHEAT"] = 150,
        ["RMCProjectileLTBCannon"] = 60,
    };

    /// <summary>Maximum hull integrity removed by a penetrating hit, overriding the round's ordinary hull fraction.</summary>
    [DataField]
    public Dictionary<EntProtoId, float> HullDamageFractions = new();

    /// <summary>Share of its damage a round the armor stopped still deals, to the struck face's modules.</summary>
    [DataField]
    public float NonPenetrationDamage = 0.1f;

    /// <summary>Penetration must reach this multiple of effective armor to count as a clean penetration.</summary>
    [DataField]
    public float MarginalPenetrationThreshold = 1.2f;

    /// <summary>Share of direct damage retained on a marginal penetration.</summary>
    [DataField]
    public float MarginalPenetrationDamage = 0.7f;

    /// <summary>Share of its maximum integrity installed hull armor loses when it stops a shell.</summary>
    [DataField]
    public float NonPenetrationArmorDamageFraction;

    /// <summary>Whether a direct shell hit may roll to cook off a tank's ammunition.</summary>
    [DataField]
    public bool ShellCookOff;
}

/// <summary>One face of a tank's armor: its thickness and how far it leans back from upright.</summary>
[DataDefinition]
public sealed partial class ArmoredFace
{
    /// <summary>Millimetres.</summary>
    [DataField]
    public float Thickness;

    /// <summary>Degrees the face leans back from upright; 0 is a vertical plate.</summary>
    [DataField]
    public float Slope;
}

/// <summary>The armor on the front, sides and rear of one height band.</summary>
[DataDefinition]
public sealed partial class ArmoredFaceSet
{
    [DataField]
    public ArmoredFace Front = new();

    [DataField]
    public ArmoredFace Side = new();

    [DataField]
    public ArmoredFace Rear = new();

    /// <summary>The face with this local outward normal; the front faces local -Y.</summary>
    public ArmoredFace Face(Vector2 normal) => normal.Y < -0.5f ? Front : normal.Y > 0.5f ? Rear : Side;
}

/// <summary>A tank's armor by height band: the turret, the hull and the running gear.</summary>
[DataDefinition]
public sealed partial class ArmoredHull
{
    [DataField]
    public ArmoredFaceSet Upper = new();

    [DataField]
    public ArmoredFaceSet Middle = new();

    [DataField]
    public ArmoredFaceSet Lower = new();

    public ArmoredFaceSet Band(VehicleHitZone zone) => zone switch
    {
        VehicleHitZone.Upper => Upper,
        VehicleHitZone.Lower => Lower,
        _ => Middle,
    };
}

/// <summary>How a face's slope and a shell's incidence combine.</summary>
public static class ArmoredBallistics
{
    /// <summary>Degrees between a path and a face's outward normal, in the plane: 0 head-on, 90 skimming.</summary>
    public static float Incidence(Vector2 direction, Vector2 normal)
    {
        if (direction.LengthSquared() < 0.0001f || normal.LengthSquared() < 0.0001f)
            return 0f;

        var cos = -Vector2.Dot(Vector2.Normalize(direction), Vector2.Normalize(normal));
        return MathHelper.RadiansToDegrees(MathF.Acos(Math.Clamp(cos, -1f, 1f)));
    }

    /// <summary>
    ///     The true angle between the shell and the armor's normal: a face leaning back by <paramref name="slope"/>
    ///     and a shell coming in <paramref name="incidence"/> off its normal in the plane combine as
    ///     cos(effective) = cos(slope) · cos(incidence).
    /// </summary>
    public static float EffectiveAngle(float slope, float incidence)
    {
        var cos = MathF.Cos(MathHelper.DegreesToRadians(slope)) * MathF.Cos(MathHelper.DegreesToRadians(incidence));
        return MathHelper.RadiansToDegrees(MathF.Acos(Math.Clamp(cos, -1f, 1f)));
    }

    /// <summary>The armor a shell must pass through at this effective angle; capped where it would skim.</summary>
    public static float EffectiveThickness(float thickness, float effectiveAngle)
    {
        return thickness / MathF.Max(MathF.Cos(MathHelper.DegreesToRadians(effectiveAngle)), 0.05f);
    }
}

/// <summary>A tank turret slowed by the rule set, remembering its own speed for when the rule ends.</summary>
[RegisterComponent]
public sealed partial class CMUArmoredTurretComponent : Component
{
    public float OriginalSpeed;
}

/// <summary>
///     Armored Warfare: tank crew looking outside see three times as far, tank turrets traverse at a fixed speed,
///     and gunners aim to tighten their spread. Tanks are the vehicles that can cook off.
/// </summary>
public sealed partial class ArmoredWarfareSystem : GameRuleSystem<CMUArmoredWarfareRuleComponent>
{
    [Dependency] private ArmoredCrewViewSystem _crewView = default!;
    [Dependency] private ArmoredGunnerSystem _gunners = default!;
    [Dependency] private VehicleTurretSystem _turrets = default!;
    [Dependency] private HardpointSystem _hardpoints = default!;

    private const string CannonHardpoint = "Cannon";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<TankCookOffComponent, TankShellCookOffAttemptEvent>(OnShellCookOffAttempt);
    }

    /// <summary>Under these rules a shell hit never sets off the ammunition; a destroyed hull still does.</summary>
    private void OnShellCookOffAttempt(Entity<TankCookOffComponent> ent, ref TankShellCookOffAttemptEvent args)
    {
        if (ActiveRule() is { ShellCookOff: false })
            args.Cancelled = true;
    }
    private static readonly TimeSpan ScanInterval = TimeSpan.FromSeconds(0.25);
    private TimeSpan _nextScan;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (Timing.CurTime < _nextScan)
            return;

        _nextScan = Timing.CurTime + ScanInterval;
        var rule = ActiveRule();
        SyncCrew(rule);
        SyncTurrets(rule);
        SyncCannons(rule);
    }

    public CMUArmoredWarfareRuleComponent? ActiveRule()
    {
        var query = QueryActiveRules();
        return query.MoveNext(out _, out _, out var rule, out _) ? rule : null;
    }

    public bool IsTank(EntityUid? vehicle) => vehicle is { } uid && HasComp<TankCookOffComponent>(uid);

    /// <summary>
    ///     The armor on the face with this outward normal in the given height band, the normal taken in that band's
    ///     own frame (the turret's for the upper band, the hull's otherwise), thickened by any armor plating that
    ///     still holds. Thickness in millimetres, slope in degrees.
    /// </summary>
    public (float Thickness, float Slope) FaceArmor(CMUArmoredWarfareRuleComponent rule, EntityUid tank,
        VehicleHitZone zone, Vector2 normal)
    {
        var hull = MetaData(tank).EntityPrototype is { } proto && rule.Hulls.TryGetValue(proto.ID, out var own)
            ? own
            : rule.DefaultHull;
        var face = hull.Band(zone).Face(normal);
        var thickness = face.Thickness;
        if (_hardpoints.CMUTryGetIntactArmor(tank, out _))
            thickness += rule.PlateThickness.Band(zone).Face(normal).Thickness;

        return (thickness, face.Slope);
    }

    /// <summary>The crew-aimed main turret's rotation relative to the hull, when the tank has one.</summary>
    public bool TryGetTurretRotation(EntityUid tank, out Angle relative)
    {
        relative = Angle.Zero;
        var turrets = EntityQueryEnumerator<VehicleTurretComponent>();
        while (turrets.MoveNext(out var uid, out var turret))
        {
            if (!turret.RotateToCursor || !_turrets.TryGetVehicle(uid, out var owner) || owner != tank)
                continue;

            relative = turret.WorldRotation;
            return true;
        }

        return false;
    }

    private void SyncCrew(CMUArmoredWarfareRuleComponent? rule)
    {
        if (rule != null)
        {
            // Every crew post looks out by pointing the player's eye at the tank itself.
            var players = EntityQueryEnumerator<ActorComponent, EyeComponent>();
            while (players.MoveNext(out var uid, out _, out var eye))
            {
                if (!IsTank(eye.Target))
                    continue;

                var post = _crewView.SetVehicle(uid, eye.Target!.Value, rule.CrewViewZoom);
                if (post == ArmoredPost.Gunner)
                {
                    var gunner = EnsureComp<CMUArmoredGunnerComponent>(uid);
                    _gunners.SetSpreads((uid, gunner), rule.NormalSpread, rule.AimSpread, rule.MovingSpread,
                        rule.MaxSpread);
                }
                else
                {
                    RemCompDeferred<CMUArmoredGunnerComponent>(uid);
                }
            }
        }

        var viewers = EntityQueryEnumerator<CMUArmoredCrewViewComponent>();
        while (viewers.MoveNext(out var uid, out var view))
        {
            if (rule != null && HasComp<ActorComponent>(uid) && TryComp(uid, out EyeComponent? eye) &&
                eye.Target == view.Vehicle && IsTank(eye.Target))
                continue;

            RemCompDeferred<CMUArmoredCrewViewComponent>(uid);
            RemCompDeferred<CMUArmoredGunnerComponent>(uid);
        }
    }

    private void SyncTurrets(CMUArmoredWarfareRuleComponent? rule)
    {
        var turrets = EntityQueryEnumerator<VehicleTurretComponent>();
        while (turrets.MoveNext(out var uid, out var turret))
        {
            var slowed = TryComp(uid, out CMUArmoredTurretComponent? armored);
            // Only the crew-aimed main turret has its own traverse; mounted guns turn with it.
            var mainTankTurret = turret.RotateToCursor && (slowed || turret.RotationSpeed > 0f) &&
                                 _turrets.TryGetVehicle(uid, out var vehicle) && IsTank(vehicle);

            if (rule != null && mainTankTurret)
            {
                if (!slowed)
                {
                    armored = AddComp<CMUArmoredTurretComponent>(uid);
                    armored.OriginalSpeed = turret.RotationSpeed;
                }

                _turrets.CMUSetRotationSpeed((uid, turret), rule.TurretDegreesPerSecond);
            }
            else if (slowed)
            {
                _turrets.CMUSetRotationSpeed((uid, turret), armored!.OriginalSpeed);
                RemComp<CMUArmoredTurretComponent>(uid);
            }
        }
    }

    private void SyncCannons(CMUArmoredWarfareRuleComponent? rule)
    {
        var guns = EntityQueryEnumerator<HardpointItemComponent, GunComponent>();
        while (guns.MoveNext(out var uid, out var hardpoint, out _))
        {
            var cannon = rule != null && hardpoint.HardpointType == CannonHardpoint &&
                         _turrets.TryGetVehicle(uid, out var vehicle) && IsTank(vehicle);

            if (cannon)
                EnsureComp<CMUArmoredCannonComponent>(uid);
            else
                RemCompDeferred<CMUArmoredCannonComponent>(uid);
        }
    }
}
