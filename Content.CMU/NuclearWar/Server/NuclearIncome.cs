using System.Linq;

namespace Content.Server.CMU14.NuclearWar;

/// <summary>What one side earned since its last report, by source.</summary>
public sealed class NuclearIncome
{
    private readonly Dictionary<string, int> _sources = new();

    public void Add(string source, int amount)
    {
        if (amount > 0)
            _sources[source] = _sources.GetValueOrDefault(source) + amount;
    }

    /// <summary>Returns the sources, largest first, and starts over.</summary>
    public List<(string Source, int Amount)> Take()
    {
        var sources = _sources.Select(pair => (pair.Key, pair.Value))
            .OrderByDescending(pair => pair.Value)
            .ThenBy(pair => pair.Key, StringComparer.Ordinal)
            .ToList();
        _sources.Clear();
        return sources;
    }
}
