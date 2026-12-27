using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server.Mind;
using Content.Shared.CMU14.Ghost;
using Content.Shared.Coordinates;
using Content.Shared.Interaction;
using Content.Shared.Weapons.Melee;
using Robust.Shared;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.CMU14.Interaction;

public sealed class CMUGhostReturnTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true, DummyTicker = false };

    [TestCase("MentorObserver", false)]
    [TestCase("RMCAdminObserver", false)]
    [TestCase("MentorObserver", true)]
    public async Task ReturnToMovedBodyRestoresControlAndMeleeRange(string observer, bool detached)
    {
        var map = await Pair.CreateTestMap();
        var session = Server.PlayerMan.Sessions.Single();
        var minds = Server.System<MindSystem>();
        EntityUid body = default;
        EntityUid mind = default;
        NetEntity bodyNet = default;
        NetEntity itemNet = default;
        await Server.WaitAssertion(() =>
        {
            Server.ResolveDependency<IConfigurationManager>().SetCVar(CVars.NetPVS, true);
            body = SEntMan.SpawnEntity("CMMobHuman", map.GridCoords);
            bodyNet = SEntMan.GetNetEntity(body);
            mind = minds.CreateMind(session.UserId, "Returning observer");
            minds.TransferTo(mind, body);
            minds.SetUserId(mind, session.UserId);
        });
        await Pair.RunTicksSync(6);
        await Server.WaitAssertion(() =>
        {
            var ghost = SEntMan.SpawnEntity(observer, map.GridCoords.Offset(new Vector2(100, 0)));
            minds.Visit(mind, ghost);
            Server.System<CMUGhostAppearanceSystem>().SetSource(ghost, body);
            Assert.That(session.AttachedEntity, Is.EqualTo(ghost));
        });
        await Pair.RunTicksSync(10);
        await Server.WaitAssertion(() =>
        {
            var moved = map.GridCoords.Offset(new Vector2(0, 3));
            Server.System<SharedTransformSystem>().SetCoordinates(body, moved);
            itemNet = SEntMan.GetNetEntity(SEntMan.SpawnEntity("CMCrowbar", moved.Offset(new Vector2(.6f, 0))));
        });
        await Pair.RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            if (detached)
                Server.PlayerMan.SetAttachedEntity(session, null);
            minds.UnVisit(mind);
            Assert.That(session.AttachedEntity, Is.EqualTo(body));
            Assert.That(Server.System<SharedInteractionSystem>().InRangeUnobstructed(body, SEntMan.GetEntity(itemNet), 1), Is.True);
        });
        await Pair.RunTicksSync(10);
        await Client.WaitAssertion(() =>
        {
            var user = CEntMan.GetEntity(bodyNet);
            Assert.That(Client.PlayerMan.LocalSession!.AttachedEntity, Is.EqualTo(user));
            Assert.That(Client.System<SharedInteractionSystem>().InRangeUnobstructed(user, CEntMan.GetEntity(itemNet), 1), Is.True);
            Assert.That(Client.System<SharedMeleeWeaponSystem>().TryGetWeapon(user, out _, out _), Is.True);
        });
    }
}
