using M3UAnalyzer.Analysis.Counts;
using M3UAnalyzer.Analysis.Matching;
using M3UAnalyzer.Analysis.Quality;
using M3UAnalyzer.Data.Catalog;

namespace M3UAnalyzer.Application.Counts;

/// <summary>Loads what is needed to open a number. The last catalog is kept, because people open several numbers of one source.</summary>
public sealed class CountService(CompareQueries items, SnapshotReportQueries reports)
{
    private readonly Lock _gate = new();
    private (string SnapshotId, CountCatalog Catalog)? _last;

    public async Task<CountCatalog> GetCatalogAsync(string snapshotId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(snapshotId);
        lock (_gate)
        {
            if (_last is { } last && last.SnapshotId == snapshotId)
            {
                return last.Catalog;
            }
        }

        var catalog = await LoadAsync(items, snapshotId, cancellationToken);
        lock (_gate)
        {
            _last = (snapshotId, catalog);
        }

        return catalog;
    }

    /// <summary>The entries, groups or sets a finding counted.</summary>
    public async Task<CountNode> OpenAsync(string snapshotId, QualityFinding finding, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(finding);
        var catalog = await GetCatalogAsync(snapshotId, cancellationToken);
        if (finding.GroupIds.Count > 0)
        {
            var groups = await reports.GetGroupMembersAsync(snapshotId, finding.GroupIds, cancellationToken);
            return Parts(groups.OrderByDescending(static group => group.ItemIds.Count).ThenBy(static group => group.RawName, StringComparer.OrdinalIgnoreCase)
                .Select(group => CountTree.Leaf(Name(group.RawName), "Every entry in this group.", catalog.PositionsOf(group.ItemIds), false)));
        }

        if (finding.Sets.Count > 0)
        {
            return Parts(finding.Sets.Select(catalog.PositionsOf).OrderByDescending(static set => set.Count)
                .Select(set => CountTree.Leaf(Name(set.Count == 0 ? null : catalog.Items[set[0]].Title), "The entries of this set.", set, false)));
        }

        return CountTree.Leaf(finding.Title, finding.Definition, catalog.PositionsOf(finding.ItemIds), false);

        // These count groups or sets, so the number is how many parts there are, not how many entries.
        CountNode Parts(IEnumerable<CountNode> parts)
        {
            var list = parts.ToList();
            return new CountNode(finding.Title, finding.Definition, list.Count, [], false, list);
        }
    }

    internal static async Task<CountCatalog> LoadAsync(CompareQueries queries, string snapshotId, CancellationToken cancellationToken)
    {
        var rows = await queries.GetItemsAsync(snapshotId, cancellationToken);
        return CountCatalog.Build(rows.Select(static item => new MatchInput(item.ItemId, item.ContentType, item.Title, item.Group, item.TmdbId)).ToList());
    }

    private static string Name(string? name) => string.IsNullOrWhiteSpace(name) ? "(no name)" : name;
}
