// ReSharper disable CheckNamespace

using Content.Shared.CMU14.Xenomorphs.Parasite;
using Content.Shared.DoAfter;
using Content.Shared.GameTicking.Components;
using Content.Shared.Popups;

namespace Content.Shared._RMC14.Xenonids.Parasite;

// CMU14: pulling a parasite off someone's face through the strip menu, while CMUHuggerStripRule runs.
public abstract partial class SharedXenoParasiteSystem
{
    private void CMUInitializeStrip()
    {
        SubscribeLocalEvent<InfectableComponent, CMUStripSlotAttemptEvent>(CMUOnStripSlotAttempt);
        SubscribeLocalEvent<InfectableComponent, CMUStripParasiteDoAfterEvent>(CMUOnStripParasite);
    }

    /// <summary>The active rule, if any. Rules only exist on the server.</summary>
    private CMUHuggerStripRuleComponent? CMUHuggerStripRule()
    {
        var rules = EntityQueryEnumerator<ActiveGameRuleComponent, CMUHuggerStripRuleComponent>();
        return rules.MoveNext(out _, out var rule) ? rule : null;
    }

    private void CMUOnStripSlotAttempt(Entity<InfectableComponent> ent, ref CMUStripSlotAttemptEvent args)
    {
        if (args.Handled || !TryComp(args.Item, out XenoParasiteComponent? parasite) ||
            parasite.CMUStripDelay is not { } delay || parasite.InfectedVictim != ent.Owner || parasite.FellOff)
        {
            return;
        }

        // Xenos and the host itself get the usual refusal.
        if (args.User == ent.Owner || HasComp<XenoComponent>(args.User))
            return;

        args.Handled = true;
        var doAfter = new DoAfterArgs(EntityManager, args.User, delay, new CMUStripParasiteDoAfterEvent(), ent, ent, args.Item)
        {
            BreakOnDamage = true,
            BreakOnMove = true,
            NeedHand = true,
            BreakOnHandChange = false,
            BlockDuplicate = true,
            CancelDuplicate = false,
            DuplicateCondition = DuplicateConditions.SameEvent,
            ForceVisible = true,
        };

        if (_doAfter.TryStartDoAfter(doAfter) && _net.IsServer)
        {
            _popup.PopupEntity(Loc.GetString("cmu-xeno-parasite-strip-start", ("user", args.User),
                ("parasite", args.Item), ("victim", ent.Owner)), ent, PopupType.MediumCaution);
        }
    }

    /// <summary>The host gets away uninfected, and the parasite dies.</summary>
    private void CMUOnStripParasite(Entity<InfectableComponent> ent, ref CMUStripParasiteDoAfterEvent args)
    {
        // Leave the outcome to the server: it alone knows whether the parasite let go in the meantime.
        if (args.Cancelled || args.Handled || _net.IsClient || args.Used is not { } uid ||
            !TryComp(uid, out XenoParasiteComponent? parasite) ||
            parasite.InfectedVictim != ent.Owner || parasite.FellOff)
        {
            return;
        }

        args.Handled = true;
        parasite.FellOff = true;
        parasite.InfectedVictim = null;
        parasite.InfectorWantsLarva = false;
        parasite.InfectorLarvaClaimPending = false;
        Dirty(uid, parasite);

        _inventory.TryUnequip(ent, "mask", true, true);
        ent.Comp.BeingInfected = false;
        Dirty(ent);
        EnsureComp<ParasiteSpentComponent>(uid);

        _popup.PopupEntity(Loc.GetString("cmu-xeno-parasite-strip-done", ("user", args.User),
            ("parasite", uid), ("victim", ent.Owner)), ent, PopupType.Medium);
    }
}
