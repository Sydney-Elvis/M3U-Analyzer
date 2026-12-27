using System.Globalization;
using M3UAnalyzer.Domain.Catalog;

namespace M3UAnalyzer.Analysis.Duplicates;

public sealed record DuplicateInput(long ItemId, ContentType ContentType, string? StreamKey, NameAnalysis Name);

public sealed record DuplicateGroup(string RuleId, string Explanation, IReadOnlyList<long> ItemIds);

public sealed record DuplicateReport(
    IReadOnlyList<DuplicateGroup> ExactDuplicates,
    IReadOnlyList<DuplicateGroup> LikelyDuplicates,
    IReadOnlyList<DuplicateGroup> VariantFamilies);

/// <summary>Repetition inside one catalog. A variant (other quality, feed, region or time shift) is not a duplicate.</summary>
public static class DuplicateDetector
{
    public const string ExactRule = "DUP-EXACT-STREAM";
    public const string LikelyRule = "DUP-SAME-NAME-VARIANT";
    public const string VariantRule = "VARIANT-FAMILY";

    public static DuplicateReport Detect(IReadOnlyList<DuplicateInput> items)
    {
        ArgumentNullException.ThrowIfNull(items);

        var exact = items.Where(static item => item.StreamKey is not null)
            .GroupBy(static item => (item.ContentType, item.StreamKey))
            .Where(static set => set.Count() > 1)
            .Select(static set => Group(ExactRule, $"{Text(set.Count())} entries point to the same stream.", set));

        var likely = items.Where(static item => item.Name.BaseKey.Length > 0)
            .GroupBy(static item => (item.ContentType, Variant(item.Name)))
            .Where(static set => set.Count() > 1 && !(set.First().StreamKey is { } key && set.All(item => item.StreamKey == key)))
            .Select(static set => Group(LikelyRule, $"{Text(set.Count())} entries have the same name and variant but different streams.", set));

        var families = items.Where(static item => item.ContentType == ContentType.Live && item.Name.BaseKey.Length > 0)
            .GroupBy(static item => item.Name.BaseKey, StringComparer.Ordinal)
            .Select(static set => (Set: set, Variants: set.Select(static item => Variant(item.Name)).Distinct().Count()))
            .Where(static family => family.Variants > 1)
            .Select(static family => Group(
                VariantRule,
                $"{Text(family.Set.Count())} entries share the name '{family.Set.Key}' in {Text(family.Variants)} variants (quality, feed, region or time shift).",
                family.Set));

        return new DuplicateReport(Sorted(exact), Sorted(likely), Sorted(families));
    }

    private static (string, string?, VideoQuality, string?, int?, string) Variant(NameAnalysis name) =>
        (name.BaseKey, name.Prefix, name.Quality, name.Feed, name.TimeShiftHours, string.Join(',', name.RegionTags));

    private static DuplicateGroup Group(string rule, string explanation, IEnumerable<DuplicateInput> items) =>
        new(rule, explanation, items.Select(static item => item.ItemId).Order().ToList());

    private static List<DuplicateGroup> Sorted(IEnumerable<DuplicateGroup> groups) => groups.OrderBy(static group => group.ItemIds[0]).ToList();

    private static string Text(int value) => value.ToString(CultureInfo.InvariantCulture);
}
