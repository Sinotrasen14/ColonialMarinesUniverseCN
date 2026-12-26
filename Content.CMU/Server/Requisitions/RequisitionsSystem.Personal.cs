using System.Linq;
using Content.Server.CMU14.ColonyEconomy;
using Content.Shared._RMC14.Requisitions;
using Content.Shared._RMC14.Requisitions.Components;
using Content.Shared.Access.Systems;
using Content.Shared.CMU14.ColonyEconomy;
using Content.Shared.CMU14.Requisitions.Airdrop;
using Content.Shared.Database;
using Robust.Shared.Prototypes;

namespace Content.Server._RMC14.Requisitions;

public sealed partial class RequisitionsSystem
{
    [Dependency] private ColonyBankSystem _personalBank = default!;
    [Dependency] private SharedIdCardSystem _personalIdCard = default!;

    private void InitializePersonal()
    {
        Subs.BuiEvents<CMUPersonalRequisitionsComponent>(RequisitionsUIKey.Key, subs =>
        {
            subs.Event<CMUPersonalAccountMsg>(OnPersonalAccount);
        });
    }

    // Someone else picking the terminal up always starts on the faction account.
    private void OpenPersonalAccount(EntityUid terminal, EntityUid user)
    {
        if (!TryComp(terminal, out CMUPersonalRequisitionsComponent? personal) || personal.User == user)
            return;

        personal.User = user;
        personal.Active = false;
    }

    private void OnPersonalAccount(Entity<CMUPersonalRequisitionsComponent> ent, ref CMUPersonalAccountMsg args)
    {
        if (!TryComp(ent, out RequisitionsComputerComponent? computer))
            return;

        ent.Comp.User = args.Actor;
        ent.Comp.Active = args.Active;
        SendUIState((ent.Owner, computer));
    }

    private bool IsPersonalAccountActive(EntityUid terminal)
    {
        return TryComp(terminal, out CMUPersonalRequisitionsComponent? personal) && personal.Active;
    }

    protected override void ApplyPersonalAccount(Entity<RequisitionsComputerComponent> computer, RequisitionsBuiState state)
    {
        if (!TryComp(computer, out CMUPersonalRequisitionsComponent? personal) ||
            personal.User is not { } user ||
            TerminatingOrDeleted(user))
        {
            return;
        }

        var hasCard = _personalIdCard.TryFindIdCard(user, out var card);
        var wait = GetPersonalCooldown(user);
        state.Personal = new CMUPersonalAccountState(personal.Active, hasCard, (int) Math.Ceiling(wait.TotalSeconds));
        if (!personal.Active)
            return;

        state.Balance = hasCard ? card.Comp.AccountBalance : 0;
        state.AvailableSlots = personal.MaxSlots;
    }

    private TimeSpan GetPersonalCooldown(EntityUid user)
    {
        return TryComp(user, out CMUPersonalRequisitionsBuyerComponent? buyer) && buyer.NextPurchase > _timing.CurTime
            ? buyer.NextPurchase - _timing.CurTime
            : TimeSpan.Zero;
    }

    private void CheckoutPersonal(
        Entity<RequisitionsComputerComponent> computer,
        EntityUid actor,
        int requestId,
        ItemizedCatalogRuntime runtime,
        Dictionary<EntProtoId, (RequisitionsItemEntry Item, int Amount)> requested,
        int cost)
    {
        var result = TryCheckoutPersonal(computer, actor, runtime, requested, cost);
        SendCheckoutResult(computer, actor, requestId, result);
        // The stock is shared, so other terminals have to hear about a purchase too.
        if (result == RequisitionsCheckoutResult.Success)
            SendUIStateAll();
        else
            SendUIState(computer);
    }

    private RequisitionsCheckoutResult TryCheckoutPersonal(
        Entity<RequisitionsComputerComponent> computer,
        EntityUid actor,
        ItemizedCatalogRuntime runtime,
        Dictionary<EntProtoId, (RequisitionsItemEntry Item, int Amount)> requested,
        int cost)
    {
        // Machines and vehicles can't be handed over without their crate.
        if (!TryComp(computer, out CMUPersonalRequisitionsComponent? personal) ||
            personal.User != actor ||
            requested.Keys.Any(id => !IsItemPrototype(id)))
        {
            return RequisitionsCheckoutResult.InvalidOrder;
        }

        if (GetPersonalCooldown(actor) > TimeSpan.Zero)
            return RequisitionsCheckoutResult.PersonalCooldown;

        if (!_personalIdCard.TryFindIdCard(actor, out var card) || _personalBank.IsLocked(card.Comp, out _))
            return RequisitionsCheckoutResult.PersonalNoCard;

        if (card.Comp.AccountBalance < cost)
            return RequisitionsCheckoutResult.InsufficientFunds;

        var plan = RequisitionsPackingPlan.Build(requested.Values, computer.Comp.ItemShipmentWeightLimit);
        if (plan.ShipmentCount > personal.MaxSlots)
            return RequisitionsCheckoutResult.PlatformFull;

        if (!TryReserveItems(runtime, requested))
            return RequisitionsCheckoutResult.InsufficientStock;

        card.Comp.AccountBalance -= cost;
        Dirty(card);
        _personalBank.RecordTransaction(card, AtmHistoryKind.Purchase, cost);
        EnsureComp<CMUPersonalRequisitionsBuyerComponent>(actor).NextPurchase = _timing.CurTime + personal.Cooldown;

        var coordinates = _transform.GetMoverCoordinates(actor);
        foreach (var (prototype, request) in requested)
        {
            for (var i = 0; i < request.Amount; i++)
                Spawn(prototype, coordinates);
        }

        _audio.PlayPvs(personal.DeliverSound, coordinates);
        var bought = string.Join(", ", requested.Select(line => $"{line.Value.Amount}x {line.Key}"));
        _adminLogs.Add(LogType.RMCRequisitionsBuy,
            $"{ToPrettyString(actor):actor} bought {bought} from requisitions with {cost} of their own money");
        return RequisitionsCheckoutResult.Success;
    }
}
