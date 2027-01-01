using M3UAnalyzer.Analysis.Matching;

namespace M3UAnalyzer.Analysis.Counts;

/// <summary>The entries of one source together with what became of each. Positions are into <see cref="Items"/>.</summary>
public sealed class CountCatalog
{
    private readonly Dictionary<string, Work> _works;
    private readonly Lazy<Dictionary<long, int>> _positions;
    private readonly Lazy<Dictionary<string, List<int>>> _entriesOf;

    private CountCatalog(IReadOnlyList<MatchInput> items, WorkList list)
    {
        Items = items;
        List = list;
        _works = list.Works.ToDictionary(static work => work.Key, StringComparer.Ordinal);
        _positions = new(() => Enumerable.Range(0, Items.Count).ToDictionary(position => Items[position].ItemId));
        _entriesOf = new(GroupEntries);
    }

    public IReadOnlyList<MatchInput> Items { get; }

    public WorkList List { get; }

    public static CountCatalog Build(IReadOnlyList<MatchInput> items) => new(items, WorkBuilder.Build(items));

    /// <summary>The work an entry belongs to. Null when it was left out.</summary>
    public Work? WorkOf(int position) => List.Entries[position].WorkKey is { } key ? _works[key] : null;

    public Work? FindWork(string key) => _works.GetValueOrDefault(key);

    /// <summary>Every entry of one work, in the provider's order.</summary>
    public IReadOnlyList<int> EntriesOf(string workKey) => _entriesOf.Value.GetValueOrDefault(workKey) ?? [];

    /// <summary>Ids this catalog does not hold are left out.</summary>
    public IReadOnlyList<int> PositionsOf(IEnumerable<long> itemIds)
    {
        ArgumentNullException.ThrowIfNull(itemIds);
        var positions = new List<int>();
        foreach (var id in itemIds)
        {
            if (_positions.Value.TryGetValue(id, out var position))
            {
                positions.Add(position);
            }
        }

        return positions;
    }

    private Dictionary<string, List<int>> GroupEntries()
    {
        var result = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        for (var position = 0; position < List.Entries.Count; position++)
        {
            if (List.Entries[position].WorkKey is { } key)
            {
                if (!result.TryGetValue(key, out var entries))
                {
                    result.Add(key, entries = []);
                }

                entries.Add(position);
            }
        }

        return result;
    }
}
