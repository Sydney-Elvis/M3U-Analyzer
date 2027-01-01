using M3UAnalyzer.Analysis.Matching;
using M3UAnalyzer.Domain.Catalog;

namespace M3UAnalyzer.Analysis.Counts;

/// <summary>A number that can be opened.</summary>
/// <param name="Meaning">One sentence: what is counted.</param>
/// <param name="Entries">The entries behind the number, as positions in the catalog. A title stands here as its first entry.</param>
/// <param name="CountsTitles">True when each entry stands for a whole title with all its copies.</param>
/// <param name="Parts">Steps that together make up the number, or empty.</param>
public sealed record CountNode(string Title, string Meaning, int Count, IReadOnlyList<int> Entries, bool CountsTitles, IReadOnlyList<CountNode> Parts);

public enum CountSplit { Group, Content, Country, Language, Quality, Year, Copies }

/// <summary>Explains the numbers of one source step by step. The parts of a number always add up to it.</summary>
public static class CountTree
{
    public const int MaxParts = 50;
    public const string NotStated = "Not stated";

    private const string LocalMeaning = "Local stations, recognised by their call sign.";
    private const string NationalMeaning = "All channels without a local call sign.";

    /// <summary>From the lines the provider sent down to the different titles that Compare counts.</summary>
    public static CountNode Section(CountCatalog catalog, ContentType type)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        var byOutcome = Enum.GetValues<EntryOutcome>().ToDictionary(static outcome => outcome, static _ => new List<int>());
        var all = new List<int>();
        for (var position = 0; position < catalog.Items.Count; position++)
        {
            if (catalog.Items[position].ContentType == type)
            {
                all.Add(position);
                byOutcome[catalog.List.Entries[position].Outcome].Add(position);
            }
        }

        if (type == ContentType.Unknown)
        {
            return Leaf("Entries of unknown type", "Neither the provider nor the address says what these are. Compare leaves them out.", all, false);
        }

        var unreadable = Leaf("Names that cannot be read", "Nothing is left of the name after removing symbols.", byOutcome[EntryOutcome.Unreadable], false);
        var copies = byOutcome[EntryOutcome.Copy];
        var titles = byOutcome[EntryOutcome.Title];
        var named = all.Where(position => catalog.List.Entries[position].WorkKey is not null).ToList();
        if (type == ContentType.Live)
        {
            return new CountNode("Live entries", "Every live line the provider sent.", all.Count, all, false,
            [
                Leaf("List headings", "Decoration such as \"#### SPORTS ####\".", byOutcome[EntryOutcome.Heading], false),
                Leaf("Event slots", "Each is for one dated event, not a channel.", byOutcome[EntryOutcome.Event], false),
                unreadable,
                new CountNode("Channel entries", "Entries that name a channel.", named.Count, named, false,
                [
                    Leaf("Extra copies", "The same channel again: another quality or a backup.", copies, false),
                    new CountNode("Different channels", "Each channel once, with all its copies. This is what Compare counts.", titles.Count, titles, true,
                    [
                        Leaf("National channels", NationalMeaning, OfKind(catalog, titles, WorkKind.Channel), true),
                        Leaf("Local channels", LocalMeaning, OfKind(catalog, titles, WorkKind.LocalChannel), true),
                    ]),
                ]),
            ]);
        }

        var (many, one) = type == ContentType.Vod ? ("movies", "Movie") : ("series", "Series");
        return new CountNode($"{one} entries", $"Every line the provider sent among its {many}.", all.Count, all, false,
        [
            unreadable,
            new CountNode("Readable entries", $"Entries that name one of the {many}.", named.Count, named, false,
            [
                Leaf("Extra copies", "The same title again: another quality or a second listing.", copies, false),
                Leaf($"Different {many}", "Each title once, with all its copies. This is what Compare counts.", titles, true),
            ]),
        ]);
    }

    /// <summary>The titles of one kind, split by what the comparison found.</summary>
    /// <param name="source">Name of the source, for the texts.</param>
    public static CountNode Compared(CountCatalog catalog, WorkKind kind, string source, IReadOnlySet<string> onlyHere, IReadOnlySet<string> unsure)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(onlyHere);
        ArgumentNullException.ThrowIfNull(unsure);
        List<int> all = [], only = [], doubtful = [], shared = [];
        for (var position = 0; position < catalog.List.Entries.Count; position++)
        {
            var use = catalog.List.Entries[position];
            if (use is { Outcome: EntryOutcome.Title, WorkKey: { } key } && catalog.FindWork(key)?.Kind == kind)
            {
                all.Add(position);
                (unsure.Contains(key) ? doubtful : onlyHere.Contains(key) ? only : shared).Add(position);
            }
        }

        var name = kind switch { WorkKind.Channel => "channels", WorkKind.LocalChannel => "local channels", WorkKind.Movie => "movies", _ => "series" };
        return new CountNode($"Different {name} in {source}", "Each title once, with all its copies.", all.Count, all, true,
        [
            Leaf("In at least one other source", "Surely the same title is in another source.", shared, true),
            Leaf($"Only in {source}", "Nothing like it in the other sources that were compared.", only, true),
            Leaf("Unsure", "Another source has something similar.", doubtful, true),
        ]);
    }

    /// <summary>A number that is explained by its entries alone.</summary>
    public static CountNode Leaf(string title, string meaning, IReadOnlyList<int> entries, bool countsTitles)
    {
        ArgumentNullException.ThrowIfNull(entries);
        return new CountNode(title, meaning, entries.Count, entries, countsTitles, []);
    }

    /// <summary>The ways this number can be split that say something about it.</summary>
    public static IReadOnlyList<CountSplit> Splits(CountCatalog catalog, CountNode node)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(node);
        bool channels = false, titles = false, languages = false;
        var contents = new HashSet<string>(StringComparer.Ordinal);
        foreach (var position in node.Entries)
        {
            contents.Add(Content(catalog, node.CountsTitles, position));
            if (catalog.WorkOf(position) is { } work)
            {
                var channel = work.Kind is WorkKind.Channel or WorkKind.LocalChannel;
                channels |= channel;
                titles |= !channel;
                languages |= channel || work.Where.Language is not null;
            }
        }

        var result = new List<CountSplit> { CountSplit.Group };
        if (contents.Count > 1)
        {
            result.Add(CountSplit.Content);
        }

        if (channels)
        {
            result.Add(CountSplit.Country);
        }

        if (languages)
        {
            result.Add(CountSplit.Language);
        }

        if (channels || titles)
        {
            result.Add(CountSplit.Quality);
        }

        if (titles)
        {
            result.Add(CountSplit.Year);
        }

        if (channels || titles)
        {
            result.Add(CountSplit.Copies);
        }

        return result;
    }

    /// <summary>The largest parts first, and one line for the rest, so they add up to the number.</summary>
    public static IReadOnlyList<CountNode> Split(CountCatalog catalog, CountNode node, CountSplit by)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(node);
        var parts = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        foreach (var position in node.Entries)
        {
            var value = Value(catalog, node.CountsTitles, position, by);
            if (!parts.TryGetValue(value, out var entries))
            {
                parts.Add(value, entries = []);
            }

            entries.Add(position);
        }

        var sorted = parts.OrderByDescending(static part => part.Value.Count).ThenBy(static part => part.Key, StringComparer.Ordinal).ToList();
        // One part too many is shown itself: a line "Others" for a single part would only hide its name.
        var shown = sorted.Count <= MaxParts + 1 ? sorted.Count : MaxParts;
        var result = sorted.Take(shown).Select(part => Leaf(part.Key, node.Meaning, part.Value, node.CountsTitles)).ToList();
        if (shown < sorted.Count)
        {
            result.Add(Leaf($"Others ({sorted.Count - shown} more)", node.Meaning, sorted.Skip(shown).SelectMany(static part => part.Value).Order().ToList(), node.CountsTitles));
        }

        return result;
    }

    private static string Value(CountCatalog catalog, bool countsTitles, int position, CountSplit by)
    {
        var work = catalog.WorkOf(position);
        switch (by)
        {
            case CountSplit.Group:
                return catalog.Items[position].Group is { } group && !string.IsNullOrWhiteSpace(group) ? group : "No group";
            case CountSplit.Country:
                return work?.Country ?? PlaceNames.Place(work?.Where.Place) ?? NotStated;
            case CountSplit.Content:
                return Content(catalog, countsTitles, position);
            case CountSplit.Language:
                return PlaceNames.Language(work?.Where.Language) ?? NotStated;
            case CountSplit.Year:
                return work?.Year?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? NotStated;
            case CountSplit.Copies:
                return work is null ? "Not a title" : work.Copies == 1 ? "1 entry" : $"{work.Copies} entries";
            default:
                var quality = countsTitles && work is not null ? work.Quality : catalog.List.Entries[position].Quality;
                return quality == VideoQuality.Unknown ? NotStated : quality.ToString();
        }
    }

    private static string Content(CountCatalog catalog, bool countsTitles, int position)
    {
        var use = catalog.List.Entries[position];
        return use.Outcome == EntryOutcome.Heading ? "List headings"
            : ContentName(countsTitles && catalog.WorkOf(position) is { } work ? work.Content : use.Content);
    }

    public static string ContentName(ContentKind content) => content switch
    {
        ContentKind.Regular => "Regular",
        ContentKind.Loop => "24/7 loops",
        ContentKind.Event => "Event slots",
        ContentKind.Replay => "Replays",
        _ => "Adult",
    };

    private static List<int> OfKind(CountCatalog catalog, List<int> titles, WorkKind kind) => titles.Where(position => catalog.WorkOf(position)?.Kind == kind).ToList();
}
