using M3UAnalyzer.Analysis.Duplicates;
using M3UAnalyzer.Domain.Catalog;
using M3UAnalyzer.Domain.Reports;
using M3Undle.Core.Events;

namespace M3UAnalyzer.Analysis.Quality;

public enum FindingSeverity { Info, Warning }

public sealed record QualityGroupInput(long GroupId, ContentType ContentType, string RawName, int ItemCount);

public sealed record QualityItemInput(long ItemId, ContentType ContentType, string DisplayTitle, string? FirstGroupName);

/// <param name="Denominator">Null when the count is not a share of anything.</param>
public sealed record QualityFinding(
    string RuleId,
    string Title,
    string Definition,
    FindingSeverity Severity,
    int Count,
    int? Denominator,
    IReadOnlyList<string> Samples);

/// <summary>Describes a catalog with stated counts. It does not score or judge.</summary>
public static class QualityRules
{
    public const int MaxSamples = 5;

    public static IReadOnlyList<QualityFinding> Evaluate(
        SnapshotAggregates aggregates,
        IReadOnlyList<QualityGroupInput> groups,
        IReadOnlyList<QualityItemInput> items,
        DuplicateReport duplicates)
    {
        ArgumentNullException.ThrowIfNull(aggregates);
        ArgumentNullException.ThrowIfNull(groups);
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(duplicates);

        var single = groups.Where(static group => group.ItemCount == 1).ToList();
        var empty = groups.Where(static group => group.ItemCount == 0).ToList();
        var separators = groups.Where(static group => !group.RawName.Any(char.IsLetterOrDigit)).ToList();
        var events = items.Where(static item => item.ContentType == ContentType.Live
            && EventChannelClassifier.Classify(item.DisplayTitle, item.FirstGroupName).IsEvent).ToList();
        var titles = items.ToDictionary(static item => item.ItemId, static item => item.DisplayTitle);

        return
        [
            new("Q001", "Groups with a single item", "Groups containing exactly one entry, out of all groups.", FindingSeverity.Info, single.Count, groups.Count, Names(single)),
            new("Q002", "Empty categories", "Categories containing no entry, out of all groups.", FindingSeverity.Info, empty.Count, groups.Count, Names(empty)),
            new("Q003", "Separator-like group names", "Groups whose name has no letter or digit, out of all groups.", FindingSeverity.Warning, separators.Count, groups.Count, Names(separators)),
            new("Q004", "Entries without a group", "Entries in no group, out of all entries.", FindingSeverity.Warning, aggregates.ItemsWithoutGroup, aggregates.TotalItems, []),
            new("Q005", "Missing titles", "Entries with an empty title, out of all entries.", FindingSeverity.Warning, aggregates.FallbackTitles, aggregates.TotalItems, []),
            new("Q006", "Live without guide id", "Live entries without a guide id, out of all live entries.", FindingSeverity.Info, aggregates.LiveWithoutTvgId, aggregates.LiveItems, []),
            new("Q007", "Live typed by default", "Live entries whose address gave no type evidence, out of all live entries.", FindingSeverity.Info, aggregates.DefaultedTypeItems, aggregates.LiveItems, []),
            new("Q008", "Event / PPV channels", "Live entries that look like one-off events, out of all live entries.", FindingSeverity.Info, events.Count, aggregates.LiveItems,
                events.Take(MaxSamples).Select(static item => item.DisplayTitle).ToList()),
            new("Q009", "Exact duplicates", "Sets of entries that point to the same stream.", FindingSeverity.Warning, duplicates.ExactDuplicates.Count, null, Sets(duplicates.ExactDuplicates, titles)),
            new("Q010", "Same name, different streams", "Sets of entries with the same name and variant but different streams.", FindingSeverity.Info, duplicates.LikelyDuplicates.Count, null, Sets(duplicates.LikelyDuplicates, titles)),
            new("Q011", "Variant families", "Live names offered in more than one quality, feed, region or time shift.", FindingSeverity.Info, duplicates.VariantFamilies.Count, null, Sets(duplicates.VariantFamilies, titles)),
        ];
    }

    private static List<string> Names(List<QualityGroupInput> groups) =>
        groups.Select(static group => group.RawName).Order(StringComparer.OrdinalIgnoreCase).Take(MaxSamples).ToList();

    /// <summary>The largest sets first, shown as "count × first title".</summary>
    private static List<string> Sets(IReadOnlyList<DuplicateGroup> sets, Dictionary<long, string> titles) =>
        sets.OrderByDescending(static set => set.ItemIds.Count).Take(MaxSamples)
            .Select(set => $"{set.ItemIds.Count} × {titles.GetValueOrDefault(set.ItemIds[0], "unknown")}")
            .ToList();
}
