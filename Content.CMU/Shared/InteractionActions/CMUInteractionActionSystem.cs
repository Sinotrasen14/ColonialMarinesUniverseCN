// CMU14: right-click interaction actions ported from the SpaceFront/Wega interaction system.
using System.Linq;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.IdentityManagement;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Shared.CMU14.Interaction;

public sealed partial class CMUInteractionActionSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IPrototypeManager _protoManager = default!;

    public override void Initialize()
    {
        base.Initialize();

        // CMU14: RMC's verb relay does not raise GetVerbsEvent for a component subscription,
        // so the generic event is handled and the target component is checked explicitly.
        SubscribeLocalEvent<GetVerbsEvent<Verb>>(OnAnyVerbs);
        SubscribeLocalEvent<CMUInteractionActionsComponent, CMUInteractionDoAfterEvent>(OnDoAfter);
    }

    private void OnAnyVerbs(GetVerbsEvent<Verb> args)
    {
        if (args.Target is not { Valid: true } target || !HasComp<CMUInteractionActionsComponent>(target))
            return;

        if (!args.CanInteract)
            return;

        var ent = new Entity<CMUInteractionActionsComponent>(target, Comp<CMUInteractionActionsComponent>(target));
        var availableActions = GetAvailableActions(args.User, ent);

        foreach (var actionProto in availableActions)
        {
            var verb = CreateVerbFromAction(actionProto, args.User, ent);
            args.Verbs.Add(verb);
        }
    }

    private void OnDoAfter(Entity<CMUInteractionActionsComponent> ent, ref CMUInteractionDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        if (!_protoManager.TryIndex(args.ActionId, out var actionProto))
            return;

        args.Handled = true;
        if (!CheckConditions(actionProto, args.User, ent))
            return;

        ExecuteAction(actionProto, args.User, ent);
    }

    private List<CMUInteractionActionPrototype> GetAvailableActions(
        EntityUid user,
        Entity<CMUInteractionActionsComponent> target)
    {
        var available = new List<CMUInteractionActionPrototype>();

        var actions = _protoManager.EnumeratePrototypes<CMUInteractionActionPrototype>()
            .Where(action => !action.Abstract);

        foreach (var actionProto in actions)
        {
            if (actionProto.OnlyInteractSelf && user != target.Owner)
                continue;

            if (!actionProto.CanInteractSelf && user == target.Owner)
                continue;

            available.Add(actionProto);
        }

        available.Sort((a, b) => b.Priority.CompareTo(a.Priority));
        return available;
    }

    private bool CheckConditions(CMUInteractionActionPrototype action, EntityUid user, EntityUid target)
    {
        if (action.Conditions.Count == 0)
            return true;

        foreach (var condition in action.Conditions)
        {
            if (!condition.CheckWithInvert(user, target, EntityManager))
                return false;
        }

        return true;
    }

    private void TryExecuteAction(CMUInteractionActionPrototype action, EntityUid user, EntityUid target)
    {
        if (!_net.IsServer)
            return;

        if (TryComp<CMUInteractionActionsComponent>(target, out var comp) &&
            comp.Cooldowns.TryGetValue(action, out var cooldownUntil) &&
            cooldownUntil > _timing.CurTime)
        {
            var seconds = Math.Ceiling((cooldownUntil - _timing.CurTime).TotalSeconds);
            _popup.PopupEntity(
                Loc.GetString("cmu-interaction-cooldown", ("seconds", seconds)),
                user,
                user,
                PopupType.SmallCaution);
            return;
        }

        if (!CheckConditions(action, user, target))
        {
            _popup.PopupEntity(
                Loc.GetString("cmu-interaction-cant-do-this"),
                user,
                user,
                PopupType.SmallCaution);
            return;
        }

        if (action.Delay > 0)
        {
            if (!string.IsNullOrWhiteSpace(action.DelayStartUserMessage))
            {
                var message = Loc.GetString(
                    action.DelayStartUserMessage,
                    ("user", Identity.Name(user, EntityManager, user)),
                    ("target", Identity.Name(target, EntityManager, user)));

                var popupType = action.DelayStartColorMessage == Color.Red
                    ? PopupType.SmallCaution
                    : PopupType.Small;
                _popup.PopupEntity(message, user, user, popupType);
            }

            if (!string.IsNullOrWhiteSpace(action.DelayStartTargetMessage))
            {
                var message = Loc.GetString(
                    action.DelayStartTargetMessage,
                    ("user", Identity.Name(user, EntityManager, target)),
                    ("target", Identity.Name(target, EntityManager, target)));

                var popupType = action.DelayStartColorMessage == Color.Red
                    ? PopupType.SmallCaution
                    : PopupType.Small;
                _popup.PopupEntity(message, target, target, popupType);
            }

            if (!string.IsNullOrWhiteSpace(action.DelayStartOtherMessage))
            {
                var filter = Filter.Pvs(target, entityManager: EntityManager)
                    .RemoveWhereAttachedEntity(uid => uid == user)
                    .RemoveWhereAttachedEntity(uid => uid == target);

                var popupType = action.DelayStartColorMessage == Color.Red
                    ? PopupType.SmallCaution
                    : PopupType.Small;
                _popup.PopupEntity(
                    Loc.GetString(
                        action.DelayStartOtherMessage,
                        ("user", Identity.Name(user, EntityManager)),
                        ("target", Identity.Name(target, EntityManager))),
                    target,
                    filter,
                    false,
                    popupType);
            }

            var doAfterArgs = new DoAfterArgs(
                EntityManager,
                user,
                TimeSpan.FromSeconds(action.Delay),
                new CMUInteractionDoAfterEvent(action),
                target,
                target)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                BreakOnHandChange = true
            };

            _doAfter.TryStartDoAfter(doAfterArgs);
            return;
        }

        ExecuteAction(action, user, target);
    }

    private void ExecuteAction(CMUInteractionActionPrototype action, EntityUid user, EntityUid target)
    {
        if (!_net.IsServer)
            return;

        foreach (var effect in action.Effects)
            effect.Apply(user, target, EntityManager);

        if (action.Cooldown <= 0)
            return;

        if (!TryComp<CMUInteractionActionsComponent>(target, out var interactionComp))
            return;

        // The component is deliberately not networked; verbs and cooldown state are
        // server-authoritative. Do not dirty it.
        interactionComp.Cooldowns[action] = _timing.CurTime + TimeSpan.FromSeconds(action.Cooldown);
    }

    private Verb CreateVerbFromAction(
        CMUInteractionActionPrototype action,
        EntityUid user,
        Entity<CMUInteractionActionsComponent> target)
    {
        return new Verb
        {
            Priority = action.Priority,
            Category = CMUVerbCategory.Interaction,
            Text = Loc.GetString(action.Name),
            Icon = action.Icon,
            Impact = LogImpact.Medium,
            DoContactInteraction = true,
            Act = () => TryExecuteAction(action, user, target)
        };
    }
}
