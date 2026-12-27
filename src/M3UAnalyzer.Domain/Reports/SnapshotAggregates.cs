using M3UAnalyzer.Domain.Catalog;
using M3UAnalyzer.Domain.Imports;

namespace M3UAnalyzer.Domain.Reports;

public sealed record SectionFact(CatalogSection Section, SectionStatus Status, int ItemCount, string? ErrorSummary);

public sealed record GroupStats(ContentType ContentType, int Groups, int EmptyGroups, int SingleItemGroups, string? LargestGroup, int LargestGroupCount);

/// <summary>Counted facts about one stored import. Account members are null when the provider did not report them.</summary>
public sealed record SnapshotAggregates(
    string SnapshotId,
    string SourceName,
    SnapshotStatus Status,
    DateTime StartedUtc,
    DateTime? FinishedUtc,
    string? AccountStatus,
    DateTime? AccountExpiresUtc,
    int? AccountMaxConnections,
    IReadOnlyList<SectionFact> Sections,
    IReadOnlyList<GroupStats> Groups,
    int TotalItems,
    int UnknownTypeItems,
    int DefaultedTypeItems,
    int FallbackTitles,
    int ItemsWithoutGroup,
    int LiveItems,
    int LiveWithoutTvgId,
    int ItemsWithoutLogo,
    int DuplicateStreamKeyExtraItems,
    int WarningCount);
