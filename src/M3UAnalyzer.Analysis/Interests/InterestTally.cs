using M3UAnalyzer.Analysis.Counts;
using M3UAnalyzer.Analysis.Matching;
using M3UAnalyzer.Domain.Catalog;

namespace M3UAnalyzer.Analysis.Interests;

/// <summary>
/// How many different regular titles one source has per place and language. Small, so the numbers for other picks
/// do not need the catalog again.
/// </summary>
public sealed class InterestTally
{
    private readonly IReadOnlyList<(ContentType Type, PlaceReading Where, int Titles)> _lines;

    private InterestTally(IReadOnlyList<(ContentType, PlaceReading, int)> lines) => _lines = lines;

    public static InterestTally Build(CountCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);

        // The possible languages follow from the place, except that there are none when the group is for several.
        return new InterestTally(catalog.List.Works.Where(static work => work.Content == ContentKind.Regular)
            .GroupBy(static work => (Type: TypeOf(work.Kind), work.Where.Place, work.Where.Language, HasPossible: work.Where.PossibleLanguages.Count > 0))
            .Select(static set => (set.Key.Type, set.First().Where, set.Count())).ToList());
    }

    /// <summary>All regular titles of a type.</summary>
    public int Total(ContentType type) => _lines.Where(line => line.Type == type).Sum(static line => line.Titles);

    public int Count(ContentType type, PickSet picks, Interest interest)
    {
        ArgumentNullException.ThrowIfNull(picks);
        return _lines.Where(line => line.Type == type && picks.Judge(line.Where) == interest).Sum(static line => line.Titles);
    }

    /// <summary>The titles behind a count, each as its first entry.</summary>
    public static IReadOnlyList<int> Positions(CountCatalog catalog, ContentType type, PickSet picks, Interest interest)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(picks);
        return Enumerable.Range(0, catalog.Items.Count)
            .Where(position => catalog.List.Entries[position].Outcome == EntryOutcome.Title
                && catalog.WorkOf(position) is { Content: ContentKind.Regular } work
                && TypeOf(work.Kind) == type
                && picks.Judge(work.Where) == interest)
            .ToList();
    }

    private static ContentType TypeOf(WorkKind kind) => kind switch { WorkKind.Movie => ContentType.Vod, WorkKind.Series => ContentType.Series, _ => ContentType.Live };
}
