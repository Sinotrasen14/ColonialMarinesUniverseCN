using Content.IntegrationTests.Fixtures;
using Content.Shared._RMC14.Vehicle;
using Content.Shared.Containers.ItemSlots;
using Robust.Client.GameObjects;
using Robust.Server.GameStates;
using DrawDepth = Content.Shared.DrawDepth.DrawDepth;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.CMU14.Vehicle;

[TestFixture]
public sealed class CMUTankTurretOffsetTest : GameTest
{
    private static readonly EntProtoId RotaryTurret = "VehicleSPPTankP17702";

    [TestCase("VehicleHumvee", "turret", "humveeturret_0", "humveecannon_0")]
    [TestCase("VehicleTank", "primary", "tank_turret_0", "ltb_cannon_0")]
    public async Task MountedArtSurvivesMissingHardpointReference(string vehicle, string slot, string turretState, string barrelState)
    {
        var map = await Pair.CreateTestMap();
        NetEntity baseNet = default;
        NetEntity barrelNet = default;
        await Server.WaitAssertion(() =>
        {
            var hull = SSpawnAtPosition(vehicle, map.GridCoords);
            var slots = Server.System<ItemSlotsSystem>();
            Assert.That(slots.TryGetSlot(hull, slot, out var mount), Is.True);
            var turret = mount!.Item!.Value;
            if (vehicle == "VehicleTank")
                Assert.That(slots.TryInsert(turret, "turret-cannon", SSpawnAtPosition("VehicleTankLTBCannon", map.GridCoords), null), Is.True);

            Assert.That(slots.TryGetSlot(turret, "turret-cannon", out var cannon), Is.True);
            Server.System<VehicleTurretSystem>().Update(0);
            var pvs = Server.System<PvsOverrideSystem>();
            pvs.AddSessionOverride(hull, ServerSession!);
            NetEntity SendVisual(EntityUid source)
            {
                var visual = SComp<VehicleTurretComponent>(source).VisualEntity!.Value;
                // Simulate the visual being sent before the item in its nested container.
                SComp<VehicleTurretVisualComponent>(visual).Turret = default;
                pvs.AddSessionOverride(visual, ServerSession!);
                return SEntMan.GetNetEntity(visual);
            }

            baseNet = SendVisual(turret);
            barrelNet = SendVisual(cannon!.Item!.Value);
        });
        await Pair.RunTicksSync(12);
        await Client.WaitAssertion(() =>
        {
            var mount = CEntMan.GetComponent<SpriteComponent>(CEntMan.GetEntity(baseNet));
            var barrel = CEntMan.GetComponent<SpriteComponent>(CEntMan.GetEntity(barrelNet));
            Assert.That(mount[0].RsiState.ToString(), Is.EqualTo(turretState));
            Assert.That(barrel[0].RsiState.ToString(), Is.EqualTo(barrelState));
            Assert.That(mount[0].Visible && barrel[0].Visible, Is.True);
            Assert.That(mount.DrawDepth, Is.GreaterThan((int) DrawDepth.OverMobs));
            Assert.That(barrel.DrawDepth, Is.GreaterThan(mount.DrawDepth));
        });
    }

    [Test]
    public async Task RotaryTurretUsesWestOffsetAtBothSectorBoundaries()
    {
        await Server.WaitAssertion(() =>
        {
            var prototype = SProtoMan.Index(RotaryTurret);
            Assert.That(prototype.TryComp<VehicleTurretComponent>(out var turret, SEntMan.ComponentFactory), Is.True);
            var system = Server.System<VehicleTurretSystem>();
            foreach (var degrees in new[] { 247.5, 292.5, -112.5, -67.5 })
            {
                var facing = Angle.FromDegrees(degrees);
                Assert.That(VehicleTurretDirectionHelpers.GetRenderAlignedCardinalDir(facing), Is.EqualTo(Direction.West));
                Assert.That(system.GetPixelOffset(turret!, facing), Is.EqualTo(turret!.PixelOffset + turret.PixelOffsetWest));
            }
        });
    }
}
