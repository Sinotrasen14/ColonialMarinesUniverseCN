using Content.Shared._RMC14.Requisitions.Components;
using Content.Shared.CMU14.ColonyEconomy;
using Content.Shared.CMU14.Requisitions;

namespace Content.Shared._RMC14.Requisitions;

public abstract partial class SharedRequisitionsSystem
{
    protected void CMUNotifyBalanceChanged(RequisitionsAccountComponent account)
    {
        if (account.Faction != "colony")
            return;

        var ev = new CMUColonyAsrsBalanceChangedEvent();
        RaiseLocalEvent(ref ev);
    }

    protected void CMUNotifyFundsEarned(string? faction, int amount, string? source)
    {
        if (amount <= 0)
            return;

        var ev = new CMUFundsEarnedEvent(faction, amount, source);
        RaiseLocalEvent(ref ev);
    }
}
