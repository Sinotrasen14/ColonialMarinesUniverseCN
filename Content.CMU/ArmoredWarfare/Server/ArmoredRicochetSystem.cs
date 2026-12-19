using System.Numerics;
using Content.Shared._RMC14.Projectiles;
using Content.Shared._RMC14.Vehicle;
using Content.Shared.CMU14.ArmoredWarfare;
using Content.Shared.Damage.Systems;
using Content.Shared.Projectiles;
using Content.Shared.Trigger.Components.Triggers;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Random;

namespace Content.Server.CMU14.ArmoredWarfare;

/// <summary>How a shell's contact with each tank it reached was judged, so a contact is only ever judged once.</summary>
[RegisterComponent]
public sealed partial class CMUArmoredRicochetRollComponent : Component
{
    public readonly Dictionary<EntityUid, ArmoredContact> Judged = new();
    public readonly HashSet<EntityUid> ArmorWearApplied = new();
    public readonly HashSet<EntityUid> MarginalPenetrations = new();
}

public enum ArmoredContact : byte
{
    /// <summary>The shell strikes the tank.</summary>
    Struck,

    /// <summary>The shell glanced off and is gone.</summary>
    Glanced,

    /// <summary>The shell was laid on the turret but its path misses it, so it flies on over the tank.</summary>
    Overflew,
}

/// <summary>
///     Armored Warfare ricochets and penetration. Every face of a tank has its own armor, thick and sloped, which the
///     shell's horizontal incidence adds to. A shell meeting a face at a steep enough effective angle may
///     glance off: the contact is cancelled before it happens, so no direct damage, hull chunk, cook-off roll or
///     contact blast follows, and the deflected path is shown only as a tracer. A round that does strike is checked
///     against the face's effective thickness, and one the armor stops deals only a fraction of its damage, to that
///     face's modules. A shell laid on the turret whose path misses the turret flies on over the tank untouched.
///     Every main-gun hit, glance or miss on a tank is reported to the firing tank's crew.
/// </summary>
public sealed partial class ArmoredRicochetSystem : EntitySystem
{
    [Dependency] private ArmoredWarfareSystem _rules = default!;
    [Dependency] private HardpointSystem _hardpoints = default!;
    [Dependency] private VehicleTopologySystem _topology = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private VehicleSystem _vehicles = default!;
    [Dependency] private SharedProjectileSystem _projectiles = default!;
    [Dependency] private IRobustRandom _random = default!;

    private static readonly SoundSpecifier RicochetSound = new SoundCollectionSpecifier("MetalBulletImpact");
    private const string Sparks = "EffectSparks";
    private const string Tracer = "CMUArmoredRicochetTracer";
    private const float TracerSpeedFraction = 0.6f;
    /// <summary>How close to a corner, in tiles, an entry may be before the struck face counts as unclear.</summary>
    private const float FaceMargin = 0.15f;

    /// <summary>The local outward normal of a tank's front: vehicles drive along local (0, -1).</summary>
    private static readonly Vector2 FrontNormal = new(0, -1);

    private readonly List<(MapCoordinates At, Vector2 Velocity, Angle Rotation, EntityUid? Firing,
        CMUArmoredHitReportEvent Report)> _glances = new();

    /// <summary>Misses whose report waits for the update, and the shooter a direct-hit cancel overwrote.</summary>
    private readonly List<(EntityUid Shell, EntityUid? Shooter, EntityUid? Firing,
        CMUArmoredHitReportEvent? Report)> _misses = new();

    public override void Initialize()
    {
        SubscribeLocalEvent<TankCookOffComponent, PreventCollideEvent>(OnPreventCollide);
        SubscribeLocalEvent<TankCookOffComponent, ProjectileReflectAttemptEvent>(OnReflectAttempt);
        SubscribeLocalEvent<TankCookOffComponent, ProjectileHitTargetEvent>(OnShellHit);
        SubscribeLocalEvent<TankCookOffProjectileComponent, BeforeProjectileHitEvent>(OnBeforeShellHit);
        SubscribeLocalEvent<TankCookOffComponent, DamageModifyEvent>(OnArmoredHullDamage,
            before: [typeof(HardpointSystem)], after: [typeof(DamageProtectionBuffSystem), typeof(VehicleMaintenanceSystem)]);
    }

    /// <summary>Shells that fly on the server meet the tank through physics, which asks first.</summary>
    private void OnPreventCollide(Entity<TankCookOffComponent> ent, ref PreventCollideEvent args)
    {
        if (!args.Cancelled && Judge(ent.Owner, args.OtherEntity, "physics") != ArmoredContact.Struck)
            args.Cancelled = true;
    }

    /// <summary>
    ///     Hits applied directly, without physics asking first (a client-predicted shot's reported hit, for one), are
    ///     judged here, just before they land.
    /// </summary>
    private void OnReflectAttempt(Entity<TankCookOffComponent> ent, ref ProjectileReflectAttemptEvent args)
    {
        if (args.Cancelled)
            return;

        // Cancelling here makes the tank the shell's shooter; a shell that flies on gets its own back.
        var shooter = args.Component.Shooter;
        var contact = Judge(ent.Owner, args.ProjUid, "direct hit");
        if (contact == ArmoredContact.Struck)
            return;

        args.Cancelled = true;
        if (contact != ArmoredContact.Overflew)
            return;

        var shell = args.ProjUid;
        var index = _misses.FindIndex(miss => miss.Shell == shell);
        if (index >= 0)
            _misses[index] = _misses[index] with { Shooter = shooter };
        else
            _misses.Add((shell, shooter, null, null));
    }

    /// <summary>
    ///     Judges a shell meeting this tank, once per shell and tank whichever way the contact arrives, and carries
    ///     out a glance or a miss. Anything but <see cref="ArmoredContact.Struck"/> means the contact must not happen.
    /// </summary>
    private ArmoredContact Judge(EntityUid tank, EntityUid shell, string via)
    {
        if (!TryComp(shell, out ProjectileComponent? projectile))
            return ArmoredContact.Struck;

        if (TryComp(shell, out CMUArmoredRicochetRollComponent? rolls) &&
            rolls.Judged.TryGetValue(tank, out var judged))
            return judged;

        if (projectile.ProjectileSpent || _rules.ActiveRule() is not { } rule)
            return ArmoredContact.Struck;

        var firing = FiringVehicle(projectile);
        if (firing != tank && Overflies(tank, shell, rule, out var miss))
        {
            rolls ??= EnsureComp<CMUArmoredRicochetRollComponent>(shell);
            rolls.Judged[tank] = ArmoredContact.Overflew;
            Log.Info($"Turret check ({via}) on {ToPrettyString(tank)}: laid on the turret, its path misses it, " +
                     "so it flies over.");
            if (projectile.Weapon is { } weapon && HasComp<CMUArmoredCannonComponent>(weapon))
                _misses.Add((shell, null, firing, miss));

            return ArmoredContact.Overflew;
        }

        if (MetaData(shell).EntityPrototype?.ID is not { } id)
            return ArmoredContact.Struck;

        if (!rule.RicochetChances.TryGetValue(id, out var maxChance))
        {
            if (!rule.RicochetProjectiles.Contains(id))
                return ArmoredContact.Struck;
            maxChance = rule.RicochetMaxChance;
        }

        if (firing == tank)
        {
            Log.Info($"Ricochet check ({via}) on {ToPrettyString(tank)}: its own shell, skipped.");
            return ArmoredContact.Struck;
        }

        rolls ??= EnsureComp<CMUArmoredRicochetRollComponent>(shell);
        var glance = RollGlance(tank, shell, rule, maxChance, via, out var strike);
        rolls.Judged[tank] = glance ? ArmoredContact.Glanced : ArmoredContact.Struck;
        if (!glance)
            return ArmoredContact.Struck;

        // The plating takes the scratch; a bare hull takes it itself.
        _hardpoints.DamageHardpoint(tank, _hardpoints.CMUTryGetIntactArmor(tank, out var plate) ? plate : tank,
            rule.RicochetScratch);

        // The glancing shell is finished: nothing it touches from here on may trigger or hurt.
        projectile.ProjectileSpent = true;
        RemComp<TriggerOnCollideComponent>(shell);
        RemComp<SpawnOnTerminateComponent>(shell);

        var velocity = _physics.GetMapLinearVelocity(shell);
        var worldNormal = _transform.GetWorldRotation(tank).RotateVec(strike.HullNormal);
        var deflected = velocity - 2 * Vector2.Dot(velocity, worldNormal) * worldNormal;
        var turn = Angle.FromWorldVec(deflected) - Angle.FromWorldVec(velocity);
        _glances.Add((_transform.GetMapCoordinates(shell), deflected * TracerSpeedFraction,
            _transform.GetWorldRotation(shell) + turn, FiringVehicle(projectile),
            Report(tank, rule, strike, true, false)));
        QueueDel(shell);
        return ArmoredContact.Glanced;
    }

    /// <summary>
    ///     Whether a shell laid on the turret misses it: its straight path never crosses the turret's outline, so it
    ///     passes over the tank. A shell laid lower, or at a tank without a turret, never overflies.
    /// </summary>
    private bool Overflies(EntityUid tank, EntityUid shell, CMUArmoredWarfareRuleComponent rule,
        out CMUArmoredHitReportEvent? report)
    {
        report = null;
        if (CompOrNull<CMUArmoredShotHeightComponent>(shell)?.Height != VehicleHitZone.Upper ||
            !TryLocalPath(tank, shell, out var hull, out var point, out var velocity) ||
            velocity.LengthSquared() < 0.0001f || TurretShape(tank, hull, rule) is not { } turretShape)
            return false;

        var (turret, outline) = turretShape;
        if (ArmoredShapes.TryEntry(outline, (-turret).RotateVec(point - hull.Center), (-turret).RotateVec(velocity),
                out _, out _, out _))
            return false;

        // Drawn passing the hull's centre as closely as it did.
        var direction = Vector2.Normalize(velocity);
        var closest = point + direction * Vector2.Dot(hull.Center - point, direction);
        report = new CMUArmoredHitReportEvent(hull, closest, direction, Vector2.Zero, false, false,
            VehicleHitZone.Upper, turret, TurretHalf(hull, rule), rule.TurretFrontAngle, true);
        return true;
    }

    private bool RollGlance(EntityUid tank, EntityUid shell, CMUArmoredWarfareRuleComponent rule, float maxChance,
        string via, out Strike strike)
    {
        // Logged so a playtest can tell why a shot did or did not glance.
        if (!TryStrike(tank, shell, rule, true, out strike))
        {
            Log.Info($"Ricochet check ({via}) on {ToPrettyString(tank)}: no clear face struck (a corner or a miss).");
            return false;
        }

        var (thickness, slope) = _rules.FaceArmor(rule, tank, strike.Zone, strike.FaceNormal);
        var incidence = ArmoredBallistics.Incidence(strike.FaceVelocity, strike.FaceNormal);
        var angle = ArmoredBallistics.EffectiveAngle(slope, incidence);
        var chance = thickness > 0f
            ? GlanceChance(angle, rule.RicochetMinAngle, rule.RicochetFullAngle, maxChance)
            : 0f;
        var glance = chance > 0f && _random.Prob(chance);
        Log.Info($"Ricochet check ({via}) on {ToPrettyString(tank)}: {strike.Zone} {FaceName(strike.FaceNormal)}, " +
                 $"{incidence:0}° incidence on a {slope:0}° slope makes {angle:0}°, chance {chance:P0}: " +
                 $"{(glance ? "glanced" : "struck")}.");
        return glance;
    }

    /// <summary>
    ///     Where a shell meets the tank: the height band it was fired at, the face it strikes in that band's frame
    ///     (the turret's own for the upper band), and where its path crosses into the hull box.
    /// </summary>
    private readonly record struct Strike(
        VehicleHitZone Zone,
        Box2 Hull,
        Vector2 Entry,
        Vector2 HullNormal,
        Vector2 HullVelocity,
        Vector2 FaceNormal,
        Vector2 FaceVelocity);

    /// <summary>
    ///     Works out the strike. A shell fired at the turret only ever strikes the turret (one that misses it flies
    ///     over; see <see cref="Overflies"/>); fired at a tank without a turret, it meets the hull instead. With
    ///     <paramref name="clearFace"/> an entry by a corner fails.
    /// </summary>
    private bool TryStrike(EntityUid tank, EntityUid shell, CMUArmoredWarfareRuleComponent rule, bool clearFace,
        out Strike strike)
    {
        strike = default;
        if (!TryLocalPath(tank, shell, out var hull, out var point, out var velocity))
            return false;

        var zone = CompOrNull<CMUArmoredShotHeightComponent>(shell)?.Height ?? VehicleHitZone.Middle;
        if (zone == VehicleHitZone.Upper)
        {
            if (TurretShape(tank, hull, rule) is { } turretShape)
            {
                var (turret, outline) = turretShape;
                var center = hull.Center;
                var turretPoint = (-turret).RotateVec(point - center);
                var turretVelocity = (-turret).RotateVec(velocity);
                if (ArmoredShapes.TryEntry(outline, turretPoint, turretVelocity, out var turretEntry,
                        out var turretNormal, out var fromCorner) &&
                    (!clearFace || fromCorner > FaceMargin))
                {
                    strike = new Strike(zone, hull, center + turret.RotateVec(turretEntry),
                        turret.RotateVec(turretNormal), velocity, turretNormal, turretVelocity);
                    return true;
                }

                return false;
            }

            zone = VehicleHitZone.Middle;
        }

        var hit = clearFace
            ? TryStruckFace(hull, point, velocity, out var entry, out var normal)
            : TryHullEntry(hull, point, velocity, out entry, out normal);
        if (!hit)
            return false;

        strike = new Strike(zone, hull, entry, normal, velocity, normal, velocity);
        return true;
    }

    /// <summary>Half the side of the turret's square, centred on the hull.</summary>
    private static float TurretHalf(Box2 hull, CMUArmoredWarfareRuleComponent rule) =>
        MathF.Min(hull.Width, hull.Height) * Math.Clamp(rule.TurretSize, 0.05f, 1f) / 2f;

    /// <summary>
    ///     The turret's rotation from the hull and its outline in its own frame, a square with a pointed nose, when
    ///     the tank has a turret.
    /// </summary>
    private (Angle Rotation, Vector2[] Outline)? TurretShape(EntityUid tank, Box2 hull,
        CMUArmoredWarfareRuleComponent rule)
    {
        if (!_rules.TryGetTurretRotation(tank, out var turret))
            return null;

        return (turret, ArmoredShapes.TurretOutline(TurretHalf(hull, rule), rule.TurretFrontAngle));
    }

    private CMUArmoredHitReportEvent Report(EntityUid tank, CMUArmoredWarfareRuleComponent rule, Strike strike,
        bool ricochet, bool stopped, bool marginal = false)
    {
        var hasTurret = _rules.TryGetTurretRotation(tank, out var turret);
        return new CMUArmoredHitReportEvent(strike.Hull, strike.Entry, Vector2.Normalize(strike.HullVelocity),
            strike.HullNormal, ricochet, stopped, strike.Zone, turret,
            hasTurret ? TurretHalf(strike.Hull, rule) : 0f, rule.TurretFrontAngle, marginal: marginal);
    }

    private static string FaceName(Vector2 normal) =>
        normal.Y < -0.5f ? "front" : normal.Y > 0.5f ? "rear" : normal.X != 0f ? "side" : "unknown face";

    /// <summary>The chance a shell glances off armor it meets at this effective angle from the armor's normal.</summary>
    public static float GlanceChance(float effectiveAngle, float minAngle, float fullAngle, float maxChance)
    {
        if (effectiveAngle <= minAngle)
            return 0f;

        var ramp = fullAngle > minAngle ? Math.Clamp((effectiveAngle - minAngle) / (fullAngle - minAngle), 0f, 1f) : 1f;
        return Math.Clamp(maxChance, 0f, 1f) * ramp;
    }

    /// <summary>A main-gun shell from another tank struck this one: tell the firing crew where it landed.</summary>
    private void OnShellHit(Entity<TankCookOffComponent> ent, ref ProjectileHitTargetEvent args)
    {
        if (_rules.ActiveRule() is not { } rule || !TryStrike(ent.Owner, args.Projectile, rule, false, out var strike) ||
            strike.HullVelocity.LengthSquared() < 0.0001f)
            return;

        // Every hit is routed to the modules of the band and face it actually struck, whatever fired it.
        var impact = EnsureComp<CMUVehicleImpactComponent>(args.Projectile);
        if (impact.Vehicle != ent.Owner)
        {
            impact.Vehicle = ent.Owner;
            impact.LocalNormal = strike.HullNormal;
            impact.Zone = strike.Zone;
            impact.Stopped = false;
        }

        if (!TryComp(args.Projectile, out ProjectileComponent? projectile) ||
            projectile.Weapon is not { } weapon || !HasComp<CMUArmoredCannonComponent>(weapon) ||
            FiringVehicle(projectile) is not { } firing || firing == ent.Owner)
            return;

        var marginal = !impact.Stopped && TryComp(args.Projectile, out CMUArmoredRicochetRollComponent? rolls) &&
                       rolls.MarginalPenetrations.Contains(ent.Owner);
        SendReport(firing, Report(ent.Owner, rule, strike, false, impact.Stopped, marginal));
    }

    private EntityUid? FiringVehicle(ProjectileComponent projectile) =>
        projectile.Weapon is { } weapon && _topology.TryGetVehicle(weapon, out var vehicle) ? vehicle : null;

    /// <summary>The tank's hull box and the shell's position and velocity in the tank's own frame.</summary>
    private bool TryLocalPath(EntityUid tank, EntityUid shell, out Box2 hull, out Vector2 point, out Vector2 velocity)
    {
        point = default;
        velocity = default;
        hull = default;
        if (!TryComp(tank, out FixturesComponent? fixtures) || !HullBounds(fixtures, out hull))
            return false;

        var rotation = _transform.GetWorldRotation(tank);
        point = (-rotation).RotateVec(_transform.GetWorldPosition(shell) - _transform.GetWorldPosition(tank));
        velocity = (-rotation).RotateVec(_physics.GetMapLinearVelocity(shell));
        return true;
    }

    /// <summary>Whether the path enters the hull box through its front face, clear of the corners.</summary>
    public static bool StruckFront(Box2 hull, Vector2 point, Vector2 velocity)
    {
        return TryStruckFace(hull, point, velocity, out _, out var normal) && normal == FrontNormal;
    }

    /// <summary>
    ///     The face a path enters the hull box through, when it is clear: physics asks before the shell touches,
    ///     from as much as a tile out, so the face is where its path enters the box, not the face nearest to it now.
    ///     An entry within <see cref="FaceMargin"/> of a corner is unclear.
    /// </summary>
    public static bool TryStruckFace(Box2 hull, Vector2 point, Vector2 velocity, out Vector2 entry, out Vector2 normal)
    {
        if (!TryHullEntry(hull, point, velocity, out entry, out normal))
            return false;

        return normal.X == 0
            ? entry.X > hull.Left + FaceMargin && entry.X < hull.Right - FaceMargin
            : entry.Y > hull.Bottom + FaceMargin && entry.Y < hull.Top - FaceMargin;
    }

    /// <summary>
    ///     Where a path through <paramref name="point"/> along <paramref name="velocity"/> crosses into the hull
    ///     box, and the outward normal of the face it crosses. A point already inside is traced back out the way it
    ///     came. False when the path misses the box.
    /// </summary>
    public static bool TryHullEntry(Box2 hull, Vector2 point, Vector2 velocity, out Vector2 entry, out Vector2 normal)
    {
        entry = default;
        normal = default;
        if (velocity.LengthSquared() < 0.0001f)
            return false;

        if (hull.Contains(point))
        {
            var back = -velocity;
            var tx = back.X > 0 ? (hull.Right - point.X) / back.X
                : back.X < 0 ? (hull.Left - point.X) / back.X
                : float.PositiveInfinity;
            var ty = back.Y > 0 ? (hull.Top - point.Y) / back.Y
                : back.Y < 0 ? (hull.Bottom - point.Y) / back.Y
                : float.PositiveInfinity;
            entry = point + back * MathF.Min(tx, ty);
            normal = tx < ty ? new Vector2(MathF.Sign(back.X), 0) : new Vector2(0, MathF.Sign(back.Y));
            return true;
        }

        // Slab test: the face entered last is the one the path crosses into the box through.
        var enter = float.NegativeInfinity;
        var exit = float.PositiveInfinity;
        if (!Slab(point.X, velocity.X, hull.Left, hull.Right, ref enter, ref exit, out _) ||
            !Slab(point.Y, velocity.Y, hull.Bottom, hull.Top, ref enter, ref exit, out var enteredY) ||
            enter > exit || exit < 0f)
            return false;

        entry = point + velocity * enter;
        normal = enteredY
            ? new Vector2(0, velocity.Y > 0 ? -1 : 1)
            : new Vector2(velocity.X > 0 ? -1 : 1, 0);
        return true;
    }

    /// <summary>
    ///     Narrows the entry and exit times along one axis; <paramref name="entered"/> is whether this axis is now
    ///     the latest entry. False when the path runs parallel to the slab outside it.
    /// </summary>
    private static bool Slab(float start, float speed, float min, float max, ref float enter, ref float exit,
        out bool entered)
    {
        entered = false;
        if (MathF.Abs(speed) < 0.0001f)
            return start >= min && start <= max;

        var near = ((speed > 0 ? min : max) - start) / speed;
        var far = ((speed > 0 ? max : min) - start) / speed;
        if (near > enter)
        {
            enter = near;
            entered = true;
        }

        exit = MathF.Min(exit, far);
        return true;
    }

    /// <summary>The local box around a body's hard fixtures.</summary>
    public static bool HullBounds(FixturesComponent fixtures, out Box2 hull)
    {
        hull = default;
        var found = false;
        foreach (var fixture in fixtures.Fixtures.Values)
        {
            if (!fixture.Hard)
                continue;

            for (var child = 0; child < fixture.Shape.ChildCount; child++)
            {
                var bounds = fixture.Shape.ComputeAABB(new Robust.Shared.Physics.Transform(Vector2.Zero, 0f), child);
                hull = found ? hull.Union(bounds) : bounds;
                found = true;
            }
        }

        return found;
    }

    public override void Update(float frameTime)
    {
        foreach (var (shell, shooter, firing, report) in _misses)
        {
            if (shooter is { } original && TryComp(shell, out ProjectileComponent? projectile))
                _projectiles.SetShooter(shell, projectile, original);

            if (firing is { } vehicle && report != null)
                SendReport(vehicle, report);
        }

        _misses.Clear();
        if (_glances.Count == 0)
            return;

        // Effects spawn outside the physics step that found the glance.
        foreach (var (at, velocity, rotation, firing, report) in _glances)
        {
            Spawn(Sparks, at);
            _audio.PlayPvs(RicochetSound, _transform.ToCoordinates(at));

            var tracer = Spawn(Tracer, at);
            _transform.SetWorldRotation(tracer, rotation);
            _physics.SetLinearVelocity(tracer, velocity);

            if (firing is { } vehicle)
                SendReport(vehicle, report);
        }

        _glances.Clear();
    }

    /// <summary>Sends a hit report to everyone crewing the firing tank: at a post looking out, or inside it.</summary>
    private void SendReport(EntityUid firing, CMUArmoredHitReportEvent report)
    {
        var crew = Filter.Empty();
        var players = EntityQueryEnumerator<ActorComponent, EyeComponent>();
        while (players.MoveNext(out var uid, out var actor, out var eye))
        {
            if (eye.Target == firing || _vehicles.TryGetVehicleFromInterior(uid, out var inside) && inside == firing)
                crew.AddPlayer(actor.PlayerSession);
        }

        var kind = report.Missed ? "missed" : report.Ricochet ? "ricochet" : report.Stopped ? "stopped"
            : report.Marginal ? "marginal penetration" : "penetrated";
        Log.Info($"Hit report ({kind}) for {ToPrettyString(firing)} sent to {crew.Count} crew.");
        RaiseNetworkEvent(report, crew);
    }
}
