using M3UAnalyzer.Analysis.Duplicates;
using M3UAnalyzer.Analysis.Quality;
using M3UAnalyzer.Analysis.Reports;
using M3UAnalyzer.Data.Catalog;

namespace M3UAnalyzer.Application.Catalog;

public sealed record CatalogReport(OverviewReport Overview, IReadOnlyList<QualityFinding> Findings);

/// <summary>Builds the overview and quality findings of one snapshot.</summary>
public sealed class ReportService(SnapshotReportQueries queries, CatalogIndexer indexer, TimeProvider timeProvider)
{
    public async Task<CatalogReport?> BuildAsync(string snapshotId, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        await indexer.EnsureAsync(snapshotId, progress, cancellationToken);
        var aggregates = await queries.GetAggregatesAsync(snapshotId, cancellationToken);
        if (aggregates is null)
        {
            return null;
        }

        progress?.Report("Checking quality");
        var groups = await queries.GetGroupsAsync(snapshotId, cancellationToken);
        var items = await queries.GetItemsAsync(snapshotId, cancellationToken);
        var duplicates = DuplicateDetector.Detect(items.Select(static item => new DuplicateInput(item.ItemId, item.ContentType, item.StreamKey, item.Name)).ToList());
        var findings = QualityRules.Evaluate(
            aggregates,
            groups.Select(static group => new QualityGroupInput(group.GroupId, group.ContentType, group.RawName, group.ItemCount)).ToList(),
            items.Select(static item => new QualityItemInput(item.ItemId, item.ContentType, item.DisplayTitle, item.FirstGroupName)).ToList(),
            duplicates);
        return new CatalogReport(OverviewReportBuilder.Build(aggregates, timeProvider.GetUtcNow().UtcDateTime), findings);
    }
}
