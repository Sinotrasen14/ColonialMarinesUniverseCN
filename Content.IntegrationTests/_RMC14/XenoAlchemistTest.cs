#pragma warning disable RA0002 // Integration regression intentionally inspects restricted component state.

using System.Linq;
using System.Numerics;
using Content.Shared.CMU14.Chemistry.Effects.Negative;
using Content.Shared.CMU14.Medical.Anatomy.Metabolism.Events;
using Content.Shared._RMC14.Chemistry.Effects;
using Content.Shared._RMC14.Chemistry.Effects.Negative;
using Content.Shared._RMC14.Slow;
using Content.Shared._RMC14.Stun;
using Content.Shared._RMC14.Xenonids.Alchemist;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared._RMC14.Xenonids.Plasma;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Actions.Events;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.EntityEffects;
using Content.Shared.EntityEffects.Effects;
using Content.Shared.FixedPoint;
using Content.Shared.Metabolism;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.StatusEffectNew;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests._RMC14;

[TestFixture]
public sealed class XenoAlchemistTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: CMXenoSpitterAlchemist
  id: RMCTestXenoSpitterAlchemistStocked
  components:
  - type: XenoAlchemist
    sagunine: 2
    cholinine: 3
    noctine: 4

- type: entity
  parent: CMXenoSpitterAlchemist
  id: RMCTestXenoSpitterAlchemistFull
  components:
  - type: XenoAlchemist
    sagunine: 20
    selectedChemical: Cholinine

- type: entity
  parent: CMXenoSpitterAlchemist
  id: RMCTestXenoSpitterAlchemistNoctineFull
  components:
  - type: XenoAlchemist
    noctine: 20

- type: entity
  parent: CMXenoSpitterAlchemist
  id: RMCTestXenoSpitterAlchemistCrynineFull
  components:
  - type: XenoAlchemist
    cholinine: 10
    noctine: 10

- type: entity
  parent: CMXenoSpitterAlchemist
  id: RMCTestXenoSpitterAlchemistPyrinineFull
  components:
  - type: XenoAlchemist
    sagunine: 10
    cholinine: 10
";

    private static readonly ProtoId<MetabolismStagePrototype> Bloodstream = "Bloodstream";

    [Test]
    public async Task TailInjectionCannotTargetSameHiveXenos()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var hive = entMan.SpawnEntity("CMXenoHive", map.GridCoords);
            var alchemist = entMan.SpawnEntity("RMCTestXenoSpitterAlchemistStocked", map.GridCoords);
            var target = entMan.SpawnEntity("CMXenoDrone", map.GridCoords.Offset(new Vector2(1, 0)));
            var action = entMan.SpawnEntity("ActionXenoTailInjection", map.GridCoords);
            var directAction = SpawnAction(entMan);
            var hiveSystem = entMan.System<SharedXenoHiveSystem>();

            try
            {
                var comp = entMan.GetComponent<XenoAlchemistComponent>(alchemist);

                hiveSystem.SetHive(alchemist, hive);
                hiveSystem.SetHive(target, hive);

                var ev = new ActionValidateEvent
                {
                    Input = new RequestPerformActionEvent(
                        entMan.GetNetEntity(action),
                        entMan.GetNetEntity(target),
                        default(GameTick)),
                    User = alchemist,
                    Provider = alchemist,
                };

                entMan.EventBus.RaiseLocalEvent(action, ref ev);
                RaiseTailInjection(entMan, alchemist, target, directAction);

                Assert.Multiple(() =>
                {
                    Assert.That(ev.Invalid, Is.True);
                    Assert.That(comp.Sagunine + comp.Cholinine + comp.Noctine, Is.EqualTo(9));
                });
            }
            finally
            {
                entMan.DeleteEntity(hive);
                entMan.DeleteEntity(alchemist);
                entMan.DeleteEntity(target);
                entMan.DeleteEntity(action);
                entMan.DeleteEntity(directAction.Owner);
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TailInjectionInjectsRealChemicalIntoHumans()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var solutions = entMan.System<SharedSolutionContainerSystem>();
            var alchemist = entMan.SpawnEntity("RMCTestXenoSpitterAlchemistStocked", map.GridCoords);
            var target = entMan.SpawnEntity("CMMobHuman", map.GridCoords.Offset(new Vector2(1, 0)));
            var action = SpawnAction(entMan);

            try
            {
                var comp = entMan.GetComponent<XenoAlchemistComponent>(alchemist);

                RaiseTailInjection(entMan, alchemist, target, action);

                Assert.That(solutions.TryGetInjectableSolution(target, out _, out var solution), Is.True);
                Assert.Multiple(() =>
                {
                    Assert.That(solution!.GetTotalPrototypeQuantity("RMCXenoAlchPurge"), Is.EqualTo(FixedPoint2.New(11)));
                    Assert.That(TotalDamage(entMan, target), Is.EqualTo(20));
                    Assert.That(comp.Sagunine + comp.Cholinine + comp.Noctine, Is.Zero);
                });
            }
            finally
            {
                entMan.DeleteEntity(alchemist);
                entMan.DeleteEntity(target);
                entMan.DeleteEntity(action.Owner);
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TailInjectionDoesNotDiscardExistingSolutionToMakeRoom()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var solutions = entMan.System<SharedSolutionContainerSystem>();
            var alchemist = entMan.SpawnEntity("RMCTestXenoSpitterAlchemistStocked", map.GridCoords);
            var target = entMan.SpawnEntity("CMMobHuman", map.GridCoords.Offset(new Vector2(1, 0)));
            var action = SpawnAction(entMan);

            try
            {
                Assert.That(solutions.TryGetInjectableSolution(target, out var solutionEnt, out var solution), Is.True);
                var existingSolution = solution!;
                var fillAmount = existingSolution.AvailableVolume - FixedPoint2.New(4);
                Assert.That(fillAmount, Is.GreaterThan(FixedPoint2.Zero));
                Assert.That(solutions.TryAddReagent(solutionEnt!.Value, "CMBicaridine", fillAmount, out var added), Is.True);
                Assert.That(added, Is.EqualTo(fillAmount));
                var originalBicaridine = existingSolution.GetTotalPrototypeQuantity("CMBicaridine");

                RaiseTailInjection(entMan, alchemist, target, action);

                Assert.Multiple(() =>
                {
                    Assert.That(existingSolution.GetTotalPrototypeQuantity("CMBicaridine"), Is.EqualTo(originalBicaridine));
                    Assert.That(existingSolution.GetTotalPrototypeQuantity("RMCXenoAlchPurge"), Is.EqualTo(FixedPoint2.New(4)));
                });
            }
            finally
            {
                entMan.DeleteEntity(alchemist);
                entMan.DeleteEntity(target);
                entMan.DeleteEntity(action.Owner);
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ProducingChemicalConsumesPlasmaAndAddsSelectedChemical()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        EntityUid alchemist = default;
        EntityUid action = default;
        var startingSagunine = 0;
        var startingPlasma = FixedPoint2.Zero;

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            alchemist = entMan.SpawnEntity("RMCTestXenoSpitterAlchemistStocked", map.GridCoords);
            action = entMan.SpawnEntity("ActionXenoProduceChemical", MapCoordinates.Nullspace);
            var comp = entMan.GetComponent<XenoAlchemistComponent>(alchemist);
            var plasma = entMan.GetComponent<XenoPlasmaComponent>(alchemist);
            startingSagunine = comp.Sagunine;
            startingPlasma = plasma.Plasma;

            var ev = new XenoProduceChemicalActionEvent
            {
                Performer = alchemist,
                Action = action,
            };
            entMan.EventBus.RaiseLocalEvent(alchemist, ev);

            Assert.Multiple(() =>
            {
                Assert.That(comp.Producing, Is.True);
                Assert.That(comp.ProducingChemical, Is.EqualTo(AlchemistChemical.Sagunine));
                Assert.That(plasma.Plasma, Is.EqualTo(startingPlasma - FixedPoint2.New(25)));
            });
        });

        await pair.RunSeconds(2.5f);

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var comp = entMan.GetComponent<XenoAlchemistComponent>(alchemist);

            Assert.Multiple(() =>
            {
                Assert.That(comp.Producing, Is.False);
                Assert.That(comp.Sagunine, Is.EqualTo(startingSagunine + comp.ProduceAmount));
            });

            entMan.DeleteEntity(alchemist);
            entMan.DeleteEntity(action);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TemporaryChemicalSpeedModifierExpiresAndRefreshesSpeed()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var xeno = entMan.SpawnEntity("CMXenoDrone", map.GridCoords);
            try
            {
                var speed = entMan.GetComponent<MovementSpeedModifierComponent>(xeno);
                var speedSystem = entMan.System<MovementSpeedModifierSystem>();
                speedSystem.RefreshMovementSpeedModifiers(xeno);
                var originalWalkSpeedModifier = speed.WalkSpeedModifier;

                var modifier = entMan.EnsureComponent<XenoTemporaryStatModifierComponent>(xeno);
                modifier.SpeedMultiplier = 0.75f;
                modifier.ExpiresAt = server.Timing.CurTime + TimeSpan.FromSeconds(1);
                speedSystem.RefreshMovementSpeedModifiers(xeno);
                Assert.That(speed.WalkSpeedModifier, Is.EqualTo(originalWalkSpeedModifier * 0.75f).Within(0.001f));

                modifier.ExpiresAt = server.Timing.CurTime - TimeSpan.FromSeconds(1);
                entMan.System<XenoAlchemistSystem>().Update(0f);

                Assert.Multiple(() =>
                {
                    Assert.That(entMan.HasComponent<XenoTemporaryStatModifierComponent>(xeno), Is.False);
                    Assert.That(speed.WalkSpeedModifier, Is.EqualTo(originalWalkSpeedModifier).Within(0.001f));
                });
            }
            finally
            {
                entMan.DeleteEntity(xeno);
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AlchemistStockpileCapsAtTwentyTotal()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var alchemist = entMan.SpawnEntity("RMCTestXenoSpitterAlchemistFull", map.GridCoords);
            var target = entMan.SpawnEntity("CMMobHuman", map.GridCoords.Offset(new Vector2(1, 0)));

            try
            {
                var comp = entMan.GetComponent<XenoAlchemistComponent>(alchemist);
                var ev = new MeleeHitEvent([target], alchemist, alchemist, new DamageSpecifier(), null);

                entMan.EventBus.RaiseLocalEvent(alchemist, ev);

                Assert.Multiple(() =>
                {
                    Assert.That(comp.MaxStockpile, Is.EqualTo(20));
                    Assert.That(comp.Sagunine + comp.Cholinine + comp.Noctine, Is.EqualTo(20));
                    Assert.That(comp.Cholinine, Is.Zero);
                });
            }
            finally
            {
                entMan.DeleteEntity(alchemist);
                entMan.DeleteEntity(target);
            }
        });

        await pair.CleanReturnAsync();
    }

    private static Entity<ActionComponent> SpawnAction(IEntityManager entMan)
    {
        var action = entMan.SpawnEntity(null, MapCoordinates.Nullspace);
        return (action, entMan.EnsureComponent<ActionComponent>(action));
    }

    private static void RaiseTailInjection(
        IEntityManager entMan,
        EntityUid xeno,
        EntityUid target,
        Entity<ActionComponent> action)
    {
        var ev = new XenoTailInjectionActionEvent
        {
            Performer = xeno,
            Action = action,
            Target = target,
        };

        entMan.EventBus.RaiseLocalEvent(xeno, ev);
    }

    private static float TotalDamage(IEntityManager entMan, EntityUid target)
    {
        return entMan.GetComponent<DamageableComponent>(target).Damage.GetTotal().Float();
    }

}

#pragma warning restore RA0002
