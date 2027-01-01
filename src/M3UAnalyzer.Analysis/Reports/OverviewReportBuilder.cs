using M3UAnalyzer.Analysis.Presentation;
using M3UAnalyzer.Domain.Imports;
using M3UAnalyzer.Domain.Reports;

namespace M3UAnalyzer.Analysis.Reports;

public sealed record OverviewCard(string Key, string Title, MetricDisplay Value, string Definition)
{
    /// <summary>The entries counted, when the card counts some and they are known.</summary>
    public IReadOnlyList<long> ItemIds { get; init; } = [];
}

public sealed record OverviewReport(string SourceName, string Freshness, IReadOnlyList<OverviewCard> Sections, IReadOnlyList<OverviewCard> Account, OverviewCard UnknownType);

/// <summary>Turns counted facts into display-ready cards. Unknown is never shown as zero.</summary>
public static class OverviewReportBuilder
{
    private const string SectionDefinition = "Items the source listed in this section.";

    public static OverviewReport Build(SnapshotAggregates aggregates, DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(aggregates);

        var sections = new List<OverviewCard>
        {
            Section(aggregates, CatalogSection.Live, "section-live", "Live entries"),
            Section(aggregates, CatalogSection.Vod, "section-vod", "Movies (VOD)"),
            Section(aggregates, CatalogSection.Series, "section-series", "Series"),
        };
        var account = new List<OverviewCard>
        {
            Fact("account-status", "Account status", aggregates.AccountStatus, "As reported by the provider."),
            Fact("account-connections", "Allowed connections", aggregates.AccountMaxConnections is { } max ? DisplayFormatter.Count(max) : null, "Streams the provider allows at once."),
            Fact("account-expires", "Expires", aggregates.AccountExpiresUtc?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), "Expiry date the provider reported."),
        };

        var freshness = "Imported " + DisplayFormatter.Age(aggregates.FinishedUtc ?? aggregates.StartedUtc, nowUtc);
        var imported = aggregates.Sections.Any(static section => section.Section != CatalogSection.Epg && section.Status == SectionStatus.Ok);
        var unknown = new OverviewCard(
            "section-unknown",
            "Entries of unknown type",
            DisplayFormatter.Section(imported ? SectionStatus.Ok : null, aggregates.UnknownTypeItems, null),
            "Neither the provider nor the address says what these are. Compare leaves them out.");
        return new OverviewReport(aggregates.SourceName, freshness, sections, account, unknown);
    }

    private static OverviewCard Section(SnapshotAggregates aggregates, CatalogSection section, string key, string title)
    {
        var fact = aggregates.Sections.FirstOrDefault(item => item.Section == section);
        return new OverviewCard(key, title, DisplayFormatter.Section(fact?.Status, fact?.ItemCount ?? 0, fact?.ErrorSummary), SectionDefinition);
    }

    private static OverviewCard Fact(string key, string title, string? value, string definition) =>
        new(key, title, value is null ? new MetricDisplay("Unknown", MetricKind.Unknown, null) : new MetricDisplay(value, MetricKind.Value, null), definition);
}
