using Content.Shared._RMC14.Xenonids.Fling; // CMU14
using Content.Shared.Actions; // CMU14
using Content.Shared.Actions.Events;

namespace Content.Shared._RMC14.Xenonids.Actions;

public sealed partial class XenoActionsSystem : EntitySystem
{
    [Dependency] private XenoSystem _xeno = default!;
    [Dependency] private SharedActionsSystem _actions = default!; // CMU14
    [Dependency] private XenoFlingSystem _fling = default!; // CMU14

    public override void Initialize()
    {
        SubscribeLocalEvent<XenoOffensiveActionComponent, ActionValidateEvent>(OnValidateActionEntityTarget);
    }

    private void OnValidateActionEntityTarget(Entity<XenoOffensiveActionComponent> ent, ref ActionValidateEvent args)
    {
        if (args.Invalid)
            return;

        if (GetEntity(args.Input.EntityTarget) is not { } target)
            return;

        // CMU14: mutations that let Fling throw hivemates
        if (_actions.GetEvent(ent) is XenoFlingActionEvent && _fling.CMUCanFlingAlly(args.User, target))
            return;

        if (!_xeno.CanAbilityAttackTarget(args.User, target, false, true))
            args.Invalid = true;
    }
}
