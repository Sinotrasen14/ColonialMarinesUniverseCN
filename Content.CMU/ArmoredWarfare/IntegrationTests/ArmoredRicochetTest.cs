using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server.CMU14.ArmoredWarfare;
using Content.Server.GameTicking;
using Content.Shared._RMC14.Vehicle;
using Content.Shared.CMU14.ArmoredWarfare;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Projectiles;
using Content.Shared.Trigger.Components.Triggers;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Events;
using Robust.Shared.Prototypes;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.CMU14.ArmoredWarfare;

/// <summary>
///     Armored Warfare ricochets against a live tank: the rule's angle window decides each contact before it
///     happens, and a glance spends nothing but a scratch on the armor plating.
/// </summary>
[TestFixture]
public sealed class ArmoredRicochetTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    private static readonly EntProtoId Rule = "CMUArmoredWarfareRule";
    private const string Tank = "VehicleTank";
    private const string Armor = "VehicleTankArmorBallistic";
    private const string Shell = "CMUProjectileLTBCannonAPFSDS";
    private const string Tracer = "CMUArmoredRicochetTracer";
    private const float Speed = 20f;
    /// <summary>With these settings a shell 70° or more off the plate's normal always glances, under 50° never.</summary>
    private const float MinAngle = 50f;
    private const float FullAngle = 70f;

    /// <summary>Local direction of a shell meeting the front plate (normal local -Y) this far off its normal.</summary>
    private static Vector2 Incoming(float degreesOffNormal)
    {
        var radians = MathHelper.DegreesToRadians(degreesOffNormal);
        return new Vector2(MathF.Sin(radians), MathF.Cos(radians));
    }

    [Test]
    public async Task ContactsAreJudgedByFaceAngleArmorAndRule()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var (tank, armor, hull) = SpawnArmoredTank(map, Vector2.Zero);
            var shooter = SEntMan.SpawnEntity(Tank, map.GridCoords.Offset(new Vector2(0, -40)));
            var front = new Vector2(0, hull.Bottom - 0.05f);

            Assert.That(Glances(tank, shooter, front, Incoming(80)), Is.False,
                "Without the rule, a grazing shell must hit as usual.");

            StartRule();
            var before = Integrity(armor);
            Assert.That(Glances(tank, shooter, front, Incoming(0)), Is.False, "A head-on hit never glances.");
            Assert.That(Glances(tank, shooter, front, Incoming(40)), Is.False, "Under the minimum angle never glances.");
            Assert.That(Glances(tank, shooter, new Vector2(hull.Right + 0.05f, hull.Bottom - 0.05f), Incoming(80)),
                Is.False, "A corner contact is unclear and hits as usual.");
            Assert.That(Integrity(armor), Is.EqualTo(before), "Hits that do not glance must not scratch the plate.");

            var shell = Fire(shooter, tank, front, Incoming(80));
            Assert.That(PreventsContact(tank, shell), Is.True, "A grazing shell on intact plating must glance.");
            Assert.That(Integrity(armor), Is.EqualTo(before - Ricochet().RicochetScratch).Within(0.01f),
                "A glance scrapes exactly its scratch off the plate.");
            Assert.That(SEntMan.GetComponent<ProjectileComponent>(shell).ProjectileSpent, Is.True);
            Assert.That(SEntMan.HasComponent<TriggerOnCollideComponent>(shell), Is.False,
                "The glancing shell must not keep its contact blast.");
            Assert.That(PreventsContact(tank, shell), Is.True, "The same contact must stay judged the same way.");

            Assert.That(Glances(tank, shooter, new Vector2(hull.Right + 0.05f, 0), new Vector2(-0.17f, 0.98f)),
                Is.True, "Every face has armor, so a graze along a side glances too.");

            var own = Fire(tank, tank, front, Incoming(80));
            Assert.That(PreventsContact(tank, own), Is.False, "A tank's own shell never glances off itself.");
            SEntMan.DeleteEntity(own);
        });

        await RunTicksSync(5);
        await Server.WaitAssertion(() =>
            Assert.That(Count(Tracer), Is.GreaterThan(0), "A glance must show its deflected tracer."));
    }

    [Test]
    public async Task BareHullStillGlances()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var (tank, armor, hull) = SpawnArmoredTank(map, Vector2.Zero);
            var shooter = SEntMan.SpawnEntity(Tank, map.GridCoords.Offset(new Vector2(0, -40)));
            StartRule();
            Server.System<HardpointSystem>().DamageHardpoint(tank, armor, Integrity(armor) + 1);
            Assert.That(Glances(tank, shooter, new Vector2(0, hull.Bottom - 0.05f), Incoming(80)), Is.True,
                "Without plating the hull's own armor still deflects a grazing shell.");
        });
    }

    /// <summary>
    ///     A head-on penetrator weighed against the struck face: through modest armor it takes its hull chunk, against
    ///     armor too thick for it it is stopped and does only a fraction of the damage.
    /// </summary>
    [Test]
    public async Task ArmorTooThickStopsTheRound()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var (open, openArmor, openHull) = SpawnArmoredTank(map, Vector2.Zero);
            var (thick, thickArmor, thickHull) = SpawnArmoredTank(map, new Vector2(30, 0));
            var shooter = SEntMan.SpawnEntity(Tank, map.GridCoords.Offset(new Vector2(0, -40)));
            var rule = StartRule();
            rule.Hulls[Tank] = UprightHull();

            var penetrated = Strike(open, openHull, out var penetratedLoss, openArmor);
            rule.Hulls[Tank].Middle.Front.Thickness = 1000;
            var armorBefore = Integrity(thickArmor);
            var stopped = Strike(thick, thickHull, out var stoppedLoss, thickArmor);

            Assert.That(penetrated.Stopped, Is.False, "120 mm of plain armor cannot stop a 230 mm penetrator.");
            Assert.That(stopped.Stopped, Is.True, "Over a metre of armor stops it.");
            var wear = SEntMan.GetComponent<HardpointIntegrityComponent>(thickArmor).MaxIntegrity *
                       rule.NonPenetrationArmorDamageFraction;
            Assert.That(armorBefore - Integrity(thickArmor), Is.GreaterThanOrEqualTo(wear),
                "A stopped hull hit must wear its installed armor plating.");
            Assert.That(stoppedLoss, Is.LessThan(penetratedLoss / 3),
                "A stopped round must do a fraction of a penetration's damage.");
            Assert.That(stopped.LocalNormal, Is.EqualTo(new Vector2(0, -1)), "It struck the front.");

            CMUVehicleImpactComponent Strike(EntityUid tank, Box2 hull, out float loss, EntityUid plate)
            {
                var before = Integrity(tank) + Integrity(plate);
                var shell = Fire(shooter, tank, new Vector2(0, hull.Bottom + 0.05f), Incoming(0));
                Server.System<SharedProjectileSystem>().ProjectileCollide(
                    (shell, SEntMan.GetComponent<ProjectileComponent>(shell),
                        SEntMan.GetComponent<PhysicsComponent>(shell)), tank, predicted: true);
                loss = before - Integrity(tank) - Integrity(plate);
                return SEntMan.GetComponent<CMUVehicleImpactComponent>(shell);
            }
        });
    }

    [TestCase(VehicleHitZone.Upper, 0.05f)]
    [TestCase(VehicleHitZone.Middle, 0.05f)]
    [TestCase(VehicleHitZone.Lower, 0.05f)]
    [TestCase(VehicleHitZone.Lower, 0.4f)]
    public async Task PenetrationSpendsHullDamageOnTheStruckBandFirst(VehicleHitZone zone, float fraction)
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var (tank, armor, hull) = SpawnArmoredTank(map, Vector2.Zero);
            var shooter = SEntMan.SpawnEntity(Tank, map.GridCoords.Offset(new Vector2(0, -40)));
            var rule = StartRule();
            rule.HullDamageFractions[Shell] = fraction;

            var slots = Server.System<ItemSlotsSystem>();
            Assert.That(slots.TryGetSlot(tank, "primary", out var turretSlot) && turretSlot.Item != null, Is.True);
            Assert.That(slots.TryGetSlot(tank, "wheel-1", out var wheelSlot) && wheelSlot.Item != null, Is.True);
            var parts = new Dictionary<VehicleHitZone, EntityUid>
            {
                [VehicleHitZone.Upper] = turretSlot!.Item!.Value,
                [VehicleHitZone.Middle] = armor,
                [VehicleHitZone.Lower] = wheelSlot!.Item!.Value,
            };
            var before = parts.ToDictionary(pair => pair.Key, pair => Integrity(pair.Value));
            var frame = SEntMan.GetComponent<HardpointIntegrityComponent>(tank);
            var beforeHull = frame.Integrity;
            var amount = frame.MaxIntegrity * fraction;

            var shell = Fire(shooter, tank, new Vector2(0, hull.Bottom + 0.05f), Incoming(0));
            SEntMan.EnsureComponent<CMUArmoredShotHeightComponent>(shell).Height = zone;
            Server.System<SharedProjectileSystem>().ProjectileCollide(
                (shell, SEntMan.GetComponent<ProjectileComponent>(shell),
                    SEntMan.GetComponent<PhysicsComponent>(shell)), tank, predicted: true);

            var impact = SEntMan.GetComponent<CMUVehicleImpactComponent>(shell);
            Assert.That(impact.Zone, Is.EqualTo(zone));
            Assert.That(impact.Stopped, Is.False);
            Assert.That(beforeHull - frame.Integrity, Is.EqualTo(amount).Within(0.05f));
            Assert.That(Integrity(parts[zone]), Is.LessThan(before[zone]));
            Assert.That(Integrity(armor), Is.LessThan(before[VehicleHitZone.Middle]),
                "Installed armor must share the hull chunk at every hit height.");

            if (fraction < 0.1f)
            {
                foreach (var (otherZone, part) in parts)
                {
                    if (otherZone != zone && otherZone != VehicleHitZone.Middle)
                        Assert.That(Integrity(part), Is.EqualTo(before[otherZone]).Within(0.01f));
                }

                if (zone == VehicleHitZone.Lower)
                {
                    Assert.That(before[VehicleHitZone.Lower] - Integrity(parts[VehicleHitZone.Lower]),
                        Is.EqualTo(amount / 2f).Within(0.05f));
                    Assert.That(before[VehicleHitZone.Middle] - Integrity(armor),
                        Is.EqualTo(amount / 2f).Within(0.05f));
                }
            }
            else
            {
                Assert.That(Integrity(parts[VehicleHitZone.Lower]), Is.Zero);
                Assert.That(Integrity(armor), Is.LessThan(before[VehicleHitZone.Middle]));
            }
        });
    }

    [TestCase("CMUProjectileLTBCannonAPFSDS")]
    [TestCase("CMUProjectileLTBCannonHEAT")]
    public async Task AntiTankShellsUseTwentyPercentHullDamage(string prototype)
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var (tank, _, hull) = SpawnArmoredTank(map, Vector2.Zero);
            var shooter = SEntMan.SpawnEntity(Tank, map.GridCoords.Offset(new Vector2(0, -40)));
            StartRule();

            var frame = SEntMan.GetComponent<HardpointIntegrityComponent>(tank);
            var before = frame.Integrity;
            var shell = Fire(shooter, tank, new Vector2(0, hull.Bottom + 0.05f), Incoming(0), prototype);
            Server.System<SharedProjectileSystem>().ProjectileCollide(
                (shell, SEntMan.GetComponent<ProjectileComponent>(shell),
                    SEntMan.GetComponent<PhysicsComponent>(shell)), tank, predicted: true);

            Assert.That(SEntMan.GetComponent<CMUVehicleImpactComponent>(shell).Stopped, Is.False);
            Assert.That(before - frame.Integrity, Is.EqualTo(frame.MaxIntegrity * 0.2f).Within(0.05f));
        });
    }

    [TestCase("CMUProjectileLTBCannonAPFSDS", 160f)]
    [TestCase("CMUProjectileLTBCannonHEAT", 100f)]
    public async Task MarginalPenetrationsLoseThirtyPercentOfTheirHullDamage(string prototype, float thickness)
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var (tank, _, hull) = SpawnArmoredTank(map, Vector2.Zero);
            var shooter = SEntMan.SpawnEntity(Tank, map.GridCoords.Offset(new Vector2(0, -40)));
            var rule = StartRule();
            rule.DefaultHull.Middle.Front.Thickness = thickness;

            var frame = SEntMan.GetComponent<HardpointIntegrityComponent>(tank);
            var before = frame.Integrity;
            var shell = Fire(shooter, tank, new Vector2(0, hull.Bottom + 0.05f), Incoming(0), prototype);
            Server.System<SharedProjectileSystem>().ProjectileCollide(
                (shell, SEntMan.GetComponent<ProjectileComponent>(shell),
                    SEntMan.GetComponent<PhysicsComponent>(shell)), tank, predicted: true);

            Assert.That(SEntMan.GetComponent<CMUVehicleImpactComponent>(shell).Stopped, Is.False);
            Assert.That(SEntMan.GetComponent<CMUArmoredRicochetRollComponent>(shell).MarginalPenetrations.Contains(tank),
                Is.True);
            Assert.That(before - frame.Integrity, Is.EqualTo(frame.MaxIntegrity * 0.14f).Within(0.05f));
        });
    }

    /// <summary>
    ///     A player's shot is predicted and its hit applied straight from the client's report, skipping physics; it
    ///     must glance all the same.
    /// </summary>
    [Test]
    public async Task PredictedHitsAreJudgedToo()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var (tank, armor, hull) = SpawnArmoredTank(map, Vector2.Zero);
            var shooter = SEntMan.SpawnEntity(Tank, map.GridCoords.Offset(new Vector2(0, -40)));
            StartRule();
            var before = Integrity(armor);
            var shell = Fire(shooter, tank, new Vector2(0, hull.Bottom + 0.05f), Incoming(80));
            var projectile = SEntMan.GetComponent<ProjectileComponent>(shell);
            Server.System<SharedProjectileSystem>().ProjectileCollide(
                (shell, projectile, SEntMan.GetComponent<PhysicsComponent>(shell)), tank, predicted: true);
            Assert.That(projectile.ProjectileSpent, Is.True, "A predicted grazing hit must glance.");
            Assert.That(Integrity(armor), Is.EqualTo(before - Ricochet().RicochetScratch).Within(0.01f),
                "The glance must cost only its scratch, not a penetrator's hit.");
        });
    }

    /// <summary>A shell that would always set a tank's ammunition off does so only without the rule set.</summary>
    [Test]
    public async Task ShellHitsNeverCookOffUnderTheRules()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var (before, _, beforeHull) = SpawnArmoredTank(map, Vector2.Zero);
            var (after, _, afterHull) = SpawnArmoredTank(map, new Vector2(30, 0));
            var shooter = SEntMan.SpawnEntity(Tank, map.GridCoords.Offset(new Vector2(0, -40)));

            Strike(before, beforeHull);
            Assert.That(SEntMan.HasComponent<ActiveTankCookOffComponent>(before), Is.True,
                "Without the rule set a certain cook-off shell must set the tank off.");

            StartRule();
            Strike(after, afterHull);
            Assert.That(SEntMan.HasComponent<ActiveTankCookOffComponent>(after), Is.False,
                "Under the rule set no shell hit may set a tank's ammunition off.");

            void Strike(EntityUid tank, Box2 hull)
            {
                var shell = Fire(shooter, tank, new Vector2(0, hull.Bottom + 0.05f), Incoming(0));
                SEntMan.GetComponent<TankCookOffProjectileComponent>(shell).CriticalChance = 1f;
                Server.System<SharedProjectileSystem>().ProjectileCollide(
                    (shell, SEntMan.GetComponent<ProjectileComponent>(shell),
                        SEntMan.GetComponent<PhysicsComponent>(shell)), tank, predicted: true);
            }
        });
    }

    /// <summary>The same windows through real physics: a fired shell reaches the hull and is judged on the way.</summary>
    [TestCase(80f, true)]
    [TestCase(0f, false)]
    public async Task FlyingShellsAreJudgedOnTheWay(float degreesOffNormal, bool glances)
    {
        var map = await Pair.CreateTestMap();
        EntityUid tank = default;
        EntityUid armor = default;
        float before = 0;
        await Server.WaitAssertion(() =>
        {
            (tank, armor, var hull) = SpawnArmoredTank(map, Vector2.Zero);
            var shooter = SEntMan.SpawnEntity(Tank, map.GridCoords.Offset(new Vector2(0, -40)));
            StartRule();
            before = Integrity(armor);

            // Start a short run before the middle of the front face so the path meets it at the chosen angle,
            // passing a shell's half-width off the plate as it crosses the centre line.
            var direction = Incoming(degreesOffNormal);
            var start = new Vector2(0, hull.Bottom - 0.1f) - direction * 3f;
            Fire(shooter, tank, start, direction);
        });

        // The tracer only lives a moment, so watch for it as the shell flies.
        var sawTracer = false;
        for (var tick = 0; tick < 30; tick++)
        {
            await RunTicksSync(1);
            await Server.WaitPost(() => sawTracer |= Count(Tracer) > 0);
        }

        await Server.WaitAssertion(() =>
        {
            Assert.That(sawTracer, Is.EqualTo(glances), "Only a glance shows a deflected tracer.");
            if (glances)
            {
                Assert.That(Integrity(armor), Is.EqualTo(before - Ricochet().RicochetScratch).Within(0.01f),
                    "A glancing shell must cost the plate its scratch and nothing more.");
            }
            else
            {
                Assert.That(before - Integrity(armor), Is.GreaterThan(Ricochet().RicochetScratch),
                    "A head-on penetrator must strike the tank as usual.");
            }
        });
    }

    /// <summary>A shell laid on the turret strikes only the turret: one whose path misses it flies on over the tank.</summary>
    [Test]
    public async Task ShellsLaidOnTheTurretFlyOverWhenWide()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var (tank, _, hull) = SpawnArmoredTank(map, Vector2.Zero);
            var shooter = SEntMan.SpawnEntity(Tank, map.GridCoords.Offset(new Vector2(0, -40)));
            StartRule();

            // Head on, so nothing here may glance: down the hull's side edge, wide of any turret, and dead centre.
            var wide = new Vector2(hull.Right - 0.1f, hull.Bottom - 0.05f);
            var centre = new Vector2(0, hull.Bottom - 0.05f);
            // The tank comes with its turret.
            Assert.That(Server.System<ArmoredWarfareSystem>().TryGetTurretRotation(tank, out _), Is.True);
            Assert.That(Prevents(wide, VehicleHitZone.Upper), Is.True,
                "Laid on the turret, a path wide of it must fly over the tank.");
            Assert.That(Prevents(centre, VehicleHitZone.Upper), Is.False, "Laid on the turret and on it, it strikes.");
            Assert.That(Prevents(wide, VehicleHitZone.Middle), Is.False, "Laid on the hull, the same path strikes.");

            Assert.That(Server.System<ItemSlotsSystem>().TryGetSlot(tank, "primary", out var slot) &&
                        slot.Item != null, Is.True);
            SEntMan.DeleteEntity(slot!.Item!.Value);
            Assert.That(Server.System<ArmoredWarfareSystem>().TryGetTurretRotation(tank, out _), Is.False);
            Assert.That(Prevents(wide, VehicleHitZone.Upper), Is.False,
                "With no turret to lay on, a shell laid high meets the hull.");

            bool Prevents(Vector2 localPoint, VehicleHitZone height)
            {
                var shell = Fire(shooter, tank, localPoint, Incoming(0));
                SEntMan.EnsureComponent<CMUArmoredShotHeightComponent>(shell).Height = height;
                var prevented = PreventsContact(tank, shell);
                var again = PreventsContact(tank, shell);
                Assert.That(again, Is.EqualTo(prevented), "A contact is judged once and stays judged.");
                SEntMan.DeleteEntity(shell);
                return prevented;
            }
        });
    }

    private (EntityUid Tank, EntityUid Armor, Box2 Hull) SpawnArmoredTank(TestMapData map, Vector2 offset)
    {
        // The test map is a single tile, and physics only looks for contacts in a grid where a body overlaps its
        // tiles; floor the area so shells meet the tank's hull, not just its centre, as on a real map.
        var maps = Server.System<SharedMapSystem>();
        for (var x = -8; x <= 8; x++)
        {
            for (var y = -8; y <= 8; y++)
            {
                maps.SetTile(map.Grid, new Vector2i(x, y), map.Tile.Tile);
            }
        }

        var tank = SEntMan.SpawnEntity(Tank, map.GridCoords.Offset(offset));
        var armor = SEntMan.SpawnEntity(Armor, map.GridCoords.Offset(offset));
        Assert.That(Server.System<ItemSlotsSystem>().TryInsert(tank, "armor", armor, null), Is.True);
        Assert.That(ArmoredRicochetSystem.HullBounds(SEntMan.GetComponent<FixturesComponent>(tank), out var hull),
            Is.True);
        return (tank, armor, hull);
    }

    private CMUArmoredWarfareRuleComponent StartRule()
    {
        Server.System<GameTicker>().StartGameRule(Rule, out var rule);
        var settings = SEntMan.GetComponent<CMUArmoredWarfareRuleComponent>(rule);
        settings.RicochetMinAngle = MinAngle;
        settings.RicochetFullAngle = FullAngle;
        settings.RicochetMaxChance = 1f;
        // Upright faces, so the effective angle is just the incidence the tests choose.
        settings.Hulls.Clear();
        settings.DefaultHull = UprightHull();
        Assert.That(Server.System<ArmoredWarfareSystem>().ActiveRule(), Is.SameAs(settings));
        return settings;
    }

    /// <summary>Upright faces in every band: 80 mm front, 40 mm sides, 30 mm rear.</summary>
    private static ArmoredHull UprightHull()
    {
        ArmoredFaceSet Faces() => new()
        {
            Front = new ArmoredFace { Thickness = 80 },
            Side = new ArmoredFace { Thickness = 40 },
            Rear = new ArmoredFace { Thickness = 30 },
        };

        return new ArmoredHull { Upper = Faces(), Middle = Faces(), Lower = Faces() };
    }

    private CMUArmoredWarfareRuleComponent Ricochet() => Server.System<ArmoredWarfareSystem>().ActiveRule()!;

    /// <summary>Fires a shell from <paramref name="gun"/> placed at a point local to the tank, along a local direction.</summary>
    private EntityUid Fire(EntityUid gun, EntityUid tank, Vector2 localPoint, Vector2 localDirection, string prototype = Shell)
    {
        var transform = Server.System<SharedTransformSystem>();
        var rotation = transform.GetWorldRotation(tank);
        var origin = transform.GetMapCoordinates(tank);
        var at = new MapCoordinates(origin.Position + rotation.RotateVec(localPoint), origin.MapId);
        var shell = SEntMan.SpawnEntity(prototype, at);
        Server.System<SharedGunSystem>().ShootProjectile(shell, rotation.RotateVec(localDirection), Vector2.Zero, gun,
            speed: Speed);
        return shell;
    }

    /// <summary>Fires a shell at the tank and reports whether it glanced, leaving no shell to fly on.</summary>
    private bool Glances(EntityUid tank, EntityUid gun, Vector2 localPoint, Vector2 localDirection)
    {
        var shell = Fire(gun, tank, localPoint, localDirection);
        var glanced = PreventsContact(tank, shell);
        SEntMan.DeleteEntity(shell);
        return glanced;
    }

    private bool PreventsContact(EntityUid tank, EntityUid shell)
    {
        var args = new PreventCollideEvent(tank, shell,
            SEntMan.GetComponent<PhysicsComponent>(tank), SEntMan.GetComponent<PhysicsComponent>(shell),
            SEntMan.GetComponent<FixturesComponent>(tank).Fixtures.Values.First(f => f.Hard),
            SEntMan.GetComponent<FixturesComponent>(shell).Fixtures.Values.First());
        SEntMan.EventBus.RaiseLocalEvent(tank, ref args);
        return args.Cancelled;
    }

    private float Integrity(EntityUid part) => SEntMan.GetComponent<HardpointIntegrityComponent>(part).Integrity;

    private int Count(string prototype) =>
        SEntMan.EntityQuery<MetaDataComponent>().Count(meta => meta.EntityPrototype?.ID == prototype);
}
