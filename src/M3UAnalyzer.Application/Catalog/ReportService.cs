using M3UAnalyzer.Analysis.Duplicates;
using M3UAnalyzer.Analysis.Interests;
using M3UAnalyzer.Analysis.Quality;
using M3UAnalyzer.Analysis.Reports;
using M3UAnalyzer.Application.Counts;
using M3UAnalyzer.Data.Catalog;
using M3UAnalyzer.Domain.Catalog;
using M3UAnalyzer.Domain.Imports;
using M3UAnalyzer.Domain.Reports;
using M3UAnalyzer.Domain.Security;

namespace M3UAnalyzer.Application.Catalog;

/// <param name="Interests">What the numbers for a person's picks are made from.</param>
/// <param name="Imported">The sections this source really has. What it holds in any other section is unknown.</param>
public sealed record CatalogReport(OverviewReport Overview, IReadOnlyList<QualityFinding> Findings, IReadOnlySet<CatalogSection> Imported, IReadOnlyList<OverviewCard> Guide, InterestTally Interests);

/// <summary>Builds the overview and quality findings of one snapshot.</summary>
public sealed class ReportService(SnapshotReportQueries queries, GuideQueries guides, CatalogIndexer indexer, CountService counts, TimeProvider timeProvider)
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
            items.Select(static item => new QualityItemInput(item.ItemId, item.ContentType, item.DisplayTitle, item.FirstGroupName, item.MissingTitle, item.NoGuideId, item.DefaultedType)).ToList(),
            duplicates);

        progress?.Report("Rating the guide");
        var guide = await GuideAsync(snapshotId, aggregates.Sections.FirstOrDefault(static section => section.Section == CatalogSection.Epg), items, cancellationToken);
        return new CatalogReport(OverviewReportBuilder.Build(aggregates, timeProvider.GetUtcNow().UtcDateTime), findings,
            aggregates.Sections.Where(static section => section.Status == SectionStatus.Ok).Select(static section => section.Section).ToHashSet(),
            guide,
            InterestTally.Build(await counts.GetCatalogAsync(snapshotId, cancellationToken)));
    }

    private async Task<IReadOnlyList<OverviewCard>> GuideAsync(string snapshotId, SectionFact? section, IReadOnlyList<ReportItem> items, CancellationToken cancellationToken)
    {
        if (await guides.GetGuideAsync(snapshotId, cancellationToken) is not { } guide)
        {
            return GuideReportBuilder.Unknown(section?.Status switch
            {
                SectionStatus.Failed => $"The guide failed. {TextRedactor.Redact(section.ErrorSummary)}",
                SectionStatus.NotRequested => "This source has no guide link or file.",
                _ => "The guide was not read yet. Choose Guide only on the Sources page.",
            });
        }

        return GuideReportBuilder.Build(
            guide.Facts.ReadUtc,
            guide.Channels,
            guide.Links.ToDictionary(static link => link.Key, static link => new GuideReportLink(link.Value.ChannelRow, link.Value.Approximate)),
            items.Where(static item => item.ContentType == ContentType.Live).Select(static item => new GuideReportEntry(item.ItemId, item.DisplayTitle, item.FirstGroupName)).ToList());
    }
}
