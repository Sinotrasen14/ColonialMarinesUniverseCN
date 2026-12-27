using Content.Shared.CMU14.Xenomorphs.Hive;

// ReSharper disable CheckNamespace
namespace Content.Shared._RMC14.Xenonids.Hive;

public abstract partial class SharedXenoHiveSystem
{
    /// <summary>Flat extra slots for <paramref name="tier"/> granted by this hive's structures.</summary>
    public int CMUBonusTierSlots(EntityUid hive, int tier)
    {
        var slots = 0;
        var query = EntityQueryEnumerator<CMUHiveTierSlotBonusComponent, HiveMemberComponent>();
        while (query.MoveNext(out _, out var bonus, out var member))
        {
            if (member.Hive == hive && bonus.Slots.TryGetValue(tier, out var extra))
                slots += extra;
        }

        return slots;
    }

    /// <summary>The fixed number of slots the game mode set for <paramref name="tier"/>, or null to use the hive's fraction.</summary>
    public int? CMUFixedTierSlots(EntityUid hive, int tier) =>
        tier == 3 ? CompOrNull<CMUHiveQuotaComponent>(hive)?.TierThreeSlots : null;
}
