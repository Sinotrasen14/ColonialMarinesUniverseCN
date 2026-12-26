namespace Content.Server.CMU14.NuclearWar;

/// <summary>Opens the castes that only Nuclear War and Crash have, such as the Shrike.</summary>
public sealed partial class NuclearWarSystem
{
    private void InitializeEvolution()
    {
        SubscribeLocalEvent<CMUNuclearEvolutionComponent, MapInitEvent>(OnNuclearEvolutionInit);
    }

    private void OnNuclearEvolutionInit(Entity<CMUNuclearEvolutionComponent> ent, ref MapInitEvent args)
    {
        if (QueryActiveRules().MoveNext(out _, out _, out _, out _))
            AddNuclearEvolutions(ent);
    }

    /// <summary>For the xenos that were there before the rule started.</summary>
    private void AddNuclearEvolutionsToAll()
    {
        var query = EntityQueryEnumerator<CMUNuclearEvolutionComponent>();
        while (query.MoveNext(out var uid, out var comp))
            AddNuclearEvolutions((uid, comp));
    }

    private void AddNuclearEvolutions(Entity<CMUNuclearEvolutionComponent> ent)
    {
        foreach (var caste in ent.Comp.EvolvesTo)
            _crashEvolution.CMUAddEvolution(ent.Owner, caste);
    }
}
