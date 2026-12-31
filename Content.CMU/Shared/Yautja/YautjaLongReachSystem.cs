using Content.Shared.Interaction;

namespace Content.Shared.CMU14.Yautja;

// for machines sat at the back of a table, yautja can use them from a bit further away
[RegisterComponent]
public sealed partial class YautjaLongReachComponent : Component
{
    [DataField]
    public float Range = 2.5f;
}

public sealed partial class YautjaLongReachSystem : EntitySystem
{
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<YautjaComponent, InRangeOverrideEvent>(OnInRangeOverride);
    }

    private void OnInRangeOverride(Entity<YautjaComponent> ent, ref InRangeOverrideEvent args)
    {
        if (args.Handled || !TryComp(args.Target, out YautjaLongReachComponent? reach))
            return;

        // coordinates overload on purpose, the entity one raises this event again.
        // too far or blocked falls through to the normal check, so you still get its popup
        // and skip the machine itself, it's solid and would block its own check
        var target = args.Target;
        if (!_interaction.InRangeUnobstructed(ent.Owner, _transform.GetMapCoordinates(target), reach.Range, predicate: e => e == target))
            return;

        args.InRange = true;
        args.Handled = true;
    }
}
