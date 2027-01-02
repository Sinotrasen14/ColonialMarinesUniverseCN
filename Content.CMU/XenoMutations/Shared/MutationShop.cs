using System.Linq;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared.CMU14.XenoMutations;

[Serializable, NetSerializable]
public enum CMUMutationShopUi : byte
{
    Key,
}

/// <param name="Step">Added to every price for each mutation owned.</param>
/// <param name="Owned">Everything bought, replaced tiers included.</param>
[Serializable, NetSerializable]
public sealed class CMUMutationShopState(int biomass, int maxBiomass, int step, List<ProtoId<CMUXenoMutationPrototype>> owned)
    : BoundUserInterfaceState
{
    public readonly int Biomass = biomass;
    public readonly int MaxBiomass = maxBiomass;
    public readonly int Step = step;
    public readonly List<ProtoId<CMUXenoMutationPrototype>> Owned = owned;
}

[Serializable, NetSerializable]
public sealed class CMUMutationBuyMsg(ProtoId<CMUXenoMutationPrototype> mutation) : BoundUserInterfaceMessage
{
    public readonly ProtoId<CMUXenoMutationPrototype> Mutation = mutation;
}

/// <summary>What a xeno can buy and for how much. The server decides with these and the shop shows them.</summary>
public static class CMUMutationShop
{
    /// <summary>
    ///     Not yet bought, and either the next tier of a bought mutation or the first of its category: like TGMC, a xeno
    ///     has one mutation of each category. A caste's own mutations take the same places as the ones for all.
    /// </summary>
    /// <param name="xeno">The xeno's entity prototype.</param>
    public static bool CanBuy(IPrototypeManager protos, List<ProtoId<CMUXenoMutationPrototype>> owned,
        CMUXenoMutationPrototype mutation, string? xeno)
    {
        if (!ForCaste(mutation, xeno))
            return false;

        if (owned.Contains(mutation.ID))
            return false;

        if (mutation.Upgrades is { } below)
            return owned.Contains(below);

        return !owned.Any(id => protos.TryIndex(id, out var other) && other.Category == mutation.Category);
    }

    public static bool ForCaste(CMUXenoMutationPrototype mutation, string? xeno) =>
        mutation.Castes.Count == 0 || xeno != null && mutation.Castes.Contains(xeno);

    public static int Price(CMUXenoMutationPrototype mutation, int step, int owned) => mutation.Cost + step * owned;

    /// <summary>
    ///     Every mutation of a category the xeno can have, with its upgrades in order: first those for all castes, the
    ///     cheapest first, then its caste's own.
    /// </summary>
    public static List<List<CMUXenoMutationPrototype>> Lines(IPrototypeManager protos, CMUMutationCategory category,
        string? xeno)
    {
        var all = protos.EnumeratePrototypes<CMUXenoMutationPrototype>().Where(m => m.Category == category && ForCaste(m, xeno)).ToList();
        var lines = new List<List<CMUXenoMutationPrototype>>();
        foreach (var first in all.Where(m => m.Upgrades == null).OrderBy(m => m.Castes.Count > 0).ThenBy(m => m.Cost).ThenBy(m => m.ID, StringComparer.Ordinal))
        {
            var line = new List<CMUXenoMutationPrototype> { first };
            while (all.Find(m => m.Upgrades?.Id == line[^1].ID) is { } next)
                line.Add(next);
            lines.Add(line);
        }

        return lines;
    }
}
