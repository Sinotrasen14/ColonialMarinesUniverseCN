using System;
using System.Numerics;
using Content.Server.CMU14.ArmoredWarfare;
using Content.Shared.CMU14.ArmoredWarfare;
using NUnit.Framework;
using Robust.Shared.Maths;

namespace Content.CMU.Tests.ArmoredWarfare;

[TestFixture]
public sealed class ArmoredWarfareTest
{
    [Test]
    public void ObserverTurnsAtMostOneHundredDegreesPerSecond()
    {
        var target = Angle.FromDegrees(90);
        var step = ArmoredRules.StepObserverAngle(Angle.Zero, target, 0.25f);
        Assert.That(Angle.ShortestDistance(Angle.Zero, step).Degrees, Is.EqualTo(25).Within(0.01));
        Assert.That(ArmoredRules.StepObserverAngle(step, target, 1f), Is.EqualTo(target));

        var start = Angle.FromDegrees(170);
        var acrossNorth = Angle.FromDegrees(-170);
        var wrapped = ArmoredRules.StepObserverAngle(start, acrossNorth, 0.1f);
        Assert.That(Math.Abs(Angle.ShortestDistance(start, wrapped).Degrees), Is.EqualTo(10).Within(0.01));
        Assert.That(Math.Abs(Angle.ShortestDistance(wrapped, acrossNorth).Degrees), Is.EqualTo(10).Within(0.01));
    }

    [Test]
    public void BearingsFollowTheMapCompass()
    {
        Assert.That(ArmoredRules.Bearing(new Vector2(0, 1)), Is.EqualTo(0f).Within(0.01f));
        Assert.That(ArmoredRules.Bearing(new Vector2(1, 0)), Is.EqualTo(90f).Within(0.01f));
        Assert.That(ArmoredRules.Bearing(new Vector2(0, -1)), Is.EqualTo(180f).Within(0.01f));
        Assert.That(ArmoredRules.Bearing(new Vector2(-1, 0)), Is.EqualTo(270f).Within(0.01f));
        Assert.That(ArmoredRules.Bearing(new Vector2(1, 1)), Is.EqualTo(45f).Within(0.01f));
    }

    [Test]
    public void ForwardOfAnUnrotatedVehicleIsSouth()
    {
        // Vehicles drive along rotation.ToWorldVec(); the compass reads that direction straight off.
        Assert.That(ArmoredRules.Bearing(Angle.Zero.ToWorldVec()), Is.EqualTo(180f).Within(0.01f));
        Assert.That(ArmoredRules.Bearing(new Angle(MathHelper.PiOver2).ToWorldVec()), Is.EqualTo(90f).Within(0.01f));
    }

    [Test]
    public void OnlyGrazingShellsCanGlance()
    {
        Assert.That(ArmoredRicochetSystem.GlanceChance(0, 60, 90, 0.75f), Is.EqualTo(0f), "head-on");
        Assert.That(ArmoredRicochetSystem.GlanceChance(45, 60, 90, 0.75f), Is.EqualTo(0f), "under the minimum");
        Assert.That(ArmoredRicochetSystem.GlanceChance(80, 60, 90, 0.75f), Is.EqualTo(0.5f).Within(0.01f));
        // Past the full angle the chance holds at its maximum.
        Assert.That(ArmoredRicochetSystem.GlanceChance(80, 50, 70, 1f), Is.EqualTo(1f));
    }

    [Test]
    public void SlopeAndIncidenceCombine()
    {
        // The front faces local -Y: a shell flying +Y meets it head-on.
        Assert.That(ArmoredBallistics.Incidence(new Vector2(0, 1), new Vector2(0, -1)), Is.EqualTo(0f).Within(0.01f));
        Assert.That(ArmoredBallistics.Incidence(new Vector2(1, 1), new Vector2(0, -1)), Is.EqualTo(45f).Within(0.01f));

        // A vertical plate keeps the incidence; a sloped one met head-on presents its slope.
        Assert.That(ArmoredBallistics.EffectiveAngle(0, 30), Is.EqualTo(30f).Within(0.01f));
        Assert.That(ArmoredBallistics.EffectiveAngle(60, 0), Is.EqualTo(60f).Within(0.01f));
        // Both together: cos(eff) = cos 60 · cos 60 = 0.25.
        Assert.That(ArmoredBallistics.EffectiveAngle(60, 60), Is.EqualTo(75.52f).Within(0.01f));

        // 80 mm at 60° is 160 mm head-on, and four times as thick when also met 60° off.
        Assert.That(ArmoredBallistics.EffectiveThickness(80, ArmoredBallistics.EffectiveAngle(60, 0)),
            Is.EqualTo(160f).Within(0.1f));
        Assert.That(ArmoredBallistics.EffectiveThickness(80, ArmoredBallistics.EffectiveAngle(60, 60)),
            Is.EqualTo(320f).Within(0.1f));
    }

    [Test]
    public void FacesAreClearAwayFromTheCorners()
    {
        var hull = new Box2(-1.2f, -1.6f, 1.2f, 1.6f);
        Assert.That(ArmoredRicochetSystem.TryStruckFace(hull, new Vector2(3, 0), new Vector2(-1, 0), out _,
            out var normal), Is.True);
        Assert.That(normal, Is.EqualTo(new Vector2(1, 0)), "right side");
        Assert.That(ArmoredRicochetSystem.TryStruckFace(hull, new Vector2(3, 1.55f), new Vector2(-1, 0), out _, out _),
            Is.False, "a side entry right by the rear corner is unclear");
    }

    [Test]
    public void OnlyPathsEnteringThroughTheFrontCount()
    {
        var hull = new Box2(-1.2f, -1.6f, 1.2f, 1.6f);
        var north = new Vector2(0, 1);
        Assert.That(ArmoredRicochetSystem.StruckFront(hull, new Vector2(0, -2.5f), north), Is.True);
        Assert.That(ArmoredRicochetSystem.StruckFront(hull, new Vector2(0, 2.5f), -north), Is.False, "rear");
        Assert.That(ArmoredRicochetSystem.StruckFront(hull, new Vector2(2, 0), new Vector2(-1, 0)), Is.False, "side");
        Assert.That(ArmoredRicochetSystem.StruckFront(hull, new Vector2(0, -2.5f), new Vector2(1, 0)), Is.False,
            "a path that passes the tank by");
        Assert.That(ArmoredRicochetSystem.StruckFront(hull, new Vector2(1.1f, -2.5f), north), Is.False,
            "an entry right by a corner is unclear");

        // Physics asks while a grazing shell is still beyond the corner; its path still enters through the front.
        var grazing = new Vector2(0.985f, 0.174f);
        Assert.That(ArmoredRicochetSystem.StruckFront(hull, new Vector2(-1.4f, -1.9f), grazing), Is.True);
        // The same angle from further back meets the side first.
        Assert.That(ArmoredRicochetSystem.StruckFront(hull, new Vector2(-3f, -1.5f), grazing), Is.False);
        // Already inside, the nearest face decides.
        Assert.That(ArmoredRicochetSystem.StruckFront(hull, new Vector2(0, -1.5f), north), Is.True);
    }

    [Test]
    public void HitReportsUseWhereThePathCrossesIntoTheHull()
    {
        var hull = new Box2(-1.2f, -1.6f, 1.2f, 1.6f);
        Assert.That(ArmoredRicochetSystem.TryHullEntry(hull, new Vector2(0.5f, -3f), new Vector2(0, 1),
            out var entry, out var normal), Is.True);
        Assert.That(entry, Is.EqualTo(new Vector2(0.5f, -1.6f)));
        Assert.That(normal, Is.EqualTo(new Vector2(0, -1)), "front");

        Assert.That(ArmoredRicochetSystem.TryHullEntry(hull, new Vector2(3, 0.4f), new Vector2(-1, 0),
            out entry, out normal), Is.True);
        Assert.That(entry, Is.EqualTo(new Vector2(1.2f, 0.4f)));
        Assert.That(normal, Is.EqualTo(new Vector2(1, 0)), "right side");

        // Reported late from inside, the shell is traced back to the rear face it came through.
        Assert.That(ArmoredRicochetSystem.TryHullEntry(hull, new Vector2(0, 1.2f), new Vector2(0, -1),
            out entry, out normal), Is.True);
        Assert.That(entry.Y, Is.EqualTo(1.6f).Within(0.0001f));
        Assert.That(normal, Is.EqualTo(new Vector2(0, 1)), "rear");

        Assert.That(ArmoredRicochetSystem.TryHullEntry(hull, new Vector2(3, 3), new Vector2(1, 0), out _, out _),
            Is.False, "a path that misses the hull");
    }

    [Test]
    public void TurretNoseTurnsAHeadOnShot()
    {
        // A 120° nose leans each front plate back 30°, so a shot straight down the barrel meets one at 30°.
        var outline = ArmoredShapes.TurretOutline(1f, 120f);
        Assert.That(outline[0].Y, Is.EqualTo(-1f - MathF.Tan(MathHelper.DegreesToRadians(30))).Within(0.001f));

        Assert.That(ArmoredShapes.TryEntry(outline, new Vector2(0.5f, -5f), new Vector2(0, 1), out _, out var normal,
            out var fromCorner), Is.True);
        Assert.That(normal.X, Is.EqualTo(0.5f).Within(0.001f), "the right front plate");
        Assert.That(normal.Y, Is.EqualTo(-0.866f).Within(0.001f));
        Assert.That(fromCorner, Is.GreaterThan(0.1f));
        Assert.That(ArmoredBallistics.Incidence(new Vector2(0, 1), normal), Is.EqualTo(30f).Within(0.01f));

        // From the side the turret is flat.
        Assert.That(ArmoredShapes.TryEntry(outline, new Vector2(5f, 0.2f), new Vector2(-1, 0), out _, out normal,
            out _), Is.True);
        Assert.That(normal, Is.EqualTo(new Vector2(1, 0)));

        // Already inside, the path is traced back to the plate it came through.
        Assert.That(ArmoredShapes.TryEntry(outline, new Vector2(-0.3f, -0.9f), new Vector2(0, 1), out _, out normal,
            out _), Is.True);
        Assert.That(normal.X, Is.EqualTo(-0.5f).Within(0.001f), "the left front plate");
    }
}
