using Content.Server.CMU14.ColonyEconomy;
using Content.Shared.Access.Systems;
using Content.Shared.CMU14.ColonyEconomy;
using Content.Shared.CMU14.NuclearWar;
using Content.Shared.CMU14.Round.Roles;
using Content.Shared.GameTicking;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Roles;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Prototypes;

namespace Content.Server.CMU14.NuclearWar;

/// <summary>
///     Gives everyone money of their own to spend on an airdrop tablet: a sum when they spawn, and more for each
///     printer stage they live to see finished.
/// </summary>
public sealed partial class NuclearWarSystem
{
    [Dependency] private ColonyBankSystem _bank = default!;
    [Dependency] private SharedIdCardSystem _idCard = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedStorageSystem _storage = default!;

    private void InitializePersonal()
    {
        // The job's own pay first, so this tops it up.
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnPersonalSpawn, after: [typeof(CMUStartingFundsSystem)]);
    }

    // The round only counts as running once everyone has spawned, so ask for the rule itself.
    private void OnPersonalSpawn(PlayerSpawnCompleteEvent ev)
    {
        if (!QueryActiveRules().MoveNext(out _, out _, out var rule, out _))
            return;

        StartPersonalAccount(ev.Mob);
        if (ev.JobId is { } job)
            GiveStarterTablet(ev.Mob, job, rule);
    }

    /// <summary>Puts the airdrop tablet in the marine's bag, else in their hands, else at their feet.</summary>
    public void GiveStarterTablet(EntityUid mob, ProtoId<JobPrototype> jobId, CMUNuclearWarRuleComponent rule)
    {
        if (rule.StarterTablet is not { } prototype || !_protos.TryIndex(jobId, out var job) ||
            job.RoundSide != RoundJobSide.Govfor || job.RoundRole is not { } role ||
            !rule.StarterTabletRoles.Contains(role))
        {
            return;
        }

        var tablet = Spawn(prototype, Transform(mob).Coordinates);
        if (_inventory.TryGetSlotEntity(mob, "back", out var back) && HasComp<StorageComponent>(back) &&
            _storage.Insert(back.Value, tablet, out _, playSound: false))
        {
            return;
        }

        _hands.PickupOrDrop(mob, tablet, checkActionBlocker: false, animate: false);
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
