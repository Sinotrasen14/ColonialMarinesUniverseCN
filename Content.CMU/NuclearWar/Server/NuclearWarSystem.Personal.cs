using Content.Server.CMU14.ColonyEconomy;
using Content.Shared.Access.Systems;
using Content.Shared.CMU14.ColonyEconomy;
using Content.Shared.CMU14.NuclearWar;
using Content.Shared.GameTicking;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;

namespace Content.Server.CMU14.NuclearWar;

/// <summary>
///     Gives everyone money of their own to spend on an airdrop tablet: a sum when they spawn, and more for each
///     printer stage they live to see finished.
/// </summary>
public sealed partial class NuclearWarSystem
{
    [Dependency] private ColonyBankSystem _bank = default!;
    [Dependency] private SharedIdCardSystem _idCard = default!;

    private void InitializePersonal()
    {
        // The job's own pay first, so this tops it up.
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnPersonalSpawn, after: [typeof(CMUStartingFundsSystem)]);
    }

    // The round only counts as running once everyone has spawned, so ask for the rule itself.
    private void OnPersonalSpawn(PlayerSpawnCompleteEvent ev)
    {
        if (QueryActiveRules().MoveNext(out _, out _, out _, out _))
            StartPersonalAccount(ev.Mob);
    }

    public void StartPersonalAccount(EntityUid mob)
    {
        if (!_idCard.TryFindIdCard(mob, out var card) ||
            card.Comp.AccountBalance >= NuclearRules.PersonalStartingFunds)
        {
            return;
        }

        card.Comp.AccountBalance = NuclearRules.PersonalStartingFunds;
        Dirty(card);
    }

    /// <summary>Pays every living marine for one finished printer stage.</summary>
    public void PayPersonalAccounts(CMUNuclearWarRuleComponent rule)
    {
        rule.PersonalFunds += NuclearRules.PersonalStageReward;
        var query = EntityQueryEnumerator<MobStateComponent>();
        while (query.MoveNext(out var uid, out var mob))
        {
            if (mob.CurrentState == MobState.Dead || !Marine(uid) || !_idCard.TryFindIdCard(uid, out var card))
                continue;

            card.Comp.AccountBalance += NuclearRules.PersonalStageReward;
            Dirty(card);
            _bank.RecordTransaction(card, AtmHistoryKind.Deposit, NuclearRules.PersonalStageReward);
        }
    }
}
