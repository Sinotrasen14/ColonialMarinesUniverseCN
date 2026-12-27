using Content.Shared.Foldable;
using Content.Shared.Physics;
using Robust.Shared.GameStates;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;

namespace Content.Shared.CMU14.Items;

[RegisterComponent, NetworkedComponent]
public sealed partial class CMUFoldableMedicalItemComponent : Component;

/// <summary>Folded equipment rests on tables. Deployed beds and IV stands still collide with them.</summary>
public sealed partial class CMUFoldableMedicalItemSystem : EntitySystem
{
    [Dependency] private SharedPhysicsSystem _physics = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<CMUFoldableMedicalItemComponent, FoldedEvent>(OnFolded);
    }

    private void OnFolded(Entity<CMUFoldableMedicalItemComponent> ent, ref FoldedEvent args)
    {
        if (!TryComp<FixturesComponent>(ent, out var fixtures) ||
            !fixtures.Fixtures.TryGetValue("fix1", out var fixture))
            return;

        var mask = args.IsFolded ? CollisionGroup.ItemMask : CollisionGroup.MobMask;
        _physics.SetCollisionMask(ent, "fix1", fixture, (int) mask, manager: fixtures);
    }
}
