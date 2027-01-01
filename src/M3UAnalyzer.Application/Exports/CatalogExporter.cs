using System.Globalization;
using M3UAnalyzer.Analysis.Counts;
using M3UAnalyzer.Analysis.Guides;
using M3UAnalyzer.Analysis.Matching;
using M3UAnalyzer.Application.Catalog;
using M3UAnalyzer.Application.Counts;
using M3UAnalyzer.Application.Guides;
using M3UAnalyzer.Application.ViewModels;
using M3UAnalyzer.Data.Catalog;
using M3UAnalyzer.Domain.Catalog;
using M3UAnalyzer.Domain.Sources;

namespace M3UAnalyzer.Application.Exports;

/// <summary>The two files of one export.</summary>
public sealed record CatalogFiles(string Groups, string Entries, int GroupCount, int EntryCount);

/// <summary>
/// Writes everything one source has: a file with a line per group, and one with a line per entry.
/// They hold names and what was read from them. No stream address, login or stream key is read for it.
/// </summary>
public sealed class CatalogExporter(CatalogIndexer indexer, CatalogQueries queries, CountService counts, GuideQueries guides)
{
    public const int MaxSamples = 12;
    public const int MaxHeadings = 25;
    public const int MaxTop = 6;
    public const string NoGroup = "(no group)";

    private static readonly string[] GroupHeader =
    [
        "Source", "Type", "Group", "Position", "Entries", "Same group name also used for",
        "Type stated by provider", "Type worked out from address", "Type assumed",
        "Different titles", "Titles only in this group", "Repeats in this group", "Entries also in other groups",
        "Event slots", "Headings", "Unreadable names", "Local channels",
        "UHD", "FHD", "HD", "SD", "Quality not stated",
        "Countries", "Name prefixes", "Networks", "First year", "Last year",
        "With guide id", "With guide channel", "With full guide",
        "Heading names", "Sample names",
    ];

    private static readonly string[] EntryHeader =
    [
        "Source", "Type", "Type known from", "Group", "Other groups", "Under heading", "Position", "Name",
        "Counted as", "Title kind", "Title id", "Country", "Network", "Call sign", "Feed", "Time shift",
        "Quality", "Year", "Name prefix", "Region tags", "Compared as",
        "Guide id", "Guide name", "Guide matched by", "Guide rating", "File type", "Other attributes",
        "Kind of content", "Place", "Language",
    ];

    public async Task<CatalogFiles> WriteAsync(SourceSummary source, string directory, DateTimeOffset localNow, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        var snapshotId = source.CurrentSnapshotId ?? throw new ArgumentException("The source has no catalog.", nameof(source));

        await indexer.EnsureAsync(snapshotId, progress, cancellationToken);
        progress?.Report("Reading the catalog");
        var items = await queries.GetExportItemsAsync(snapshotId, cancellationToken);
        var groups = (await queries.GetGroupsAsync(snapshotId, null, cancellationToken)).OrderBy(static group => TypeOrder(group.ContentType)).ThenBy(static group => group.GroupId).ToList();
        var links = await queries.GetGroupLinksAsync(snapshotId, cancellationToken);
        var catalog = await counts.GetCatalogAsync(snapshotId, cancellationToken);
        var guide = await guides.GetGuideAsync(snapshotId, cancellationToken);

        progress?.Report("Writing the files");
        var entries = Describe(items, groups, links, catalog.List.Entries, catalog.FindWork, guide);
        var (name, stamp) = (CsvFile.SafeName(source.Name), CsvFile.Stamp(localNow));
        var groupFile = await CsvFile.WriteAsync(directory, $"{name}-groups-{stamp}.csv", GroupRows(source.Name, groups, entries, guide is not null), cancellationToken);
        var entryFile = await CsvFile.WriteAsync(directory, $"{name}-entries-{stamp}.csv", EntryRows(source.Name, entries, guide is not null), cancellationToken);
        return new CatalogFiles(groupFile, entryFile, groups.Count, items.Count);
    }

    /// <summary>One entry with everything both files need.</summary>
    private sealed record Entry(ExportItem Item, EntryUse Use, Work? Work, IReadOnlyList<GroupListItem> Groups, string? Heading, string? GuideRule, string? GuideRating)
    {
        public string Name => string.IsNullOrWhiteSpace(Item.RawTitle) ? Item.DisplayTitle : Item.RawTitle;
    }

    private static List<Entry> Describe(
        IReadOnlyList<ExportItem> items,
        List<GroupListItem> groups,
        IReadOnlyList<GroupLink> links,
        IReadOnlyList<EntryUse> uses,
        Func<string, Work?> findWork,
        StoredGuide? guide)
    {
        var groupById = groups.ToDictionary(static group => group.GroupId);
        var groupsOf = links.ToLookup(static link => link.ItemId, link => groupById[link.GroupId]);
        var useOf = uses.ToDictionary(static use => use.ItemId);
        var ratings = new Dictionary<long, string>();
        var headings = new Dictionary<long, string>();
        var entries = new List<Entry>(items.Count);
        foreach (var item in items)
        {
            var use = useOf[item.ItemId];
            var own = groupsOf[item.ItemId].ToList();
            string? rule = null;
            string? rating = null;
            if (guide is not null && guide.Links.TryGetValue(item.ItemId, out var link))
            {
                rule = GuideText.Rule(link.Rule);
                rating = link.Approximate ? GuideText.Unclear : Rate(link.ChannelRow);
            }

            // A heading stands above the entries that follow it in the same group.
            var above = own.Count > 0 && headings.TryGetValue(own[0].GroupId, out var found) ? found : null;
            var entry = new Entry(item, use, use.WorkKey is { } key ? findWork(key) : null, own, use.Outcome == EntryOutcome.Heading ? null : above, rule, rating);
            entries.Add(entry);
            if (use.Outcome == EntryOutcome.Heading)
            {
                foreach (var group in own)
                {
                    headings[group.GroupId] = entry.Name;
                }
            }
        }

        return entries;

        string Rate(long channelRow)
        {
            if (!ratings.TryGetValue(channelRow, out var text))
            {
                text = GuideText.Rating(GuideRater.Rate(guide.Channels[channelRow], new DateTimeOffset(guide.Facts.ReadUtc, TimeSpan.Zero)).Rating);
                ratings.Add(channelRow, text);
            }

            return text;
        }
    }

    private static IEnumerable<IEnumerable<string?>> GroupRows(string source, List<GroupListItem> groups, List<Entry> entries, bool guideKnown)
    {
        yield return GroupHeader;

        var members = entries.SelectMany(static entry => entry.Groups.Select(group => (group.GroupId, entry))).ToLookup(static pair => pair.GroupId, static pair => pair.entry);
        var typesOf = groups.ToLookup(static group => group.RawName, static group => group.ContentType, StringComparer.OrdinalIgnoreCase);

        // In how many groups a title is. No group at all counts as a place too.
        var placesOf = entries.Where(static entry => entry.Use.WorkKey is not null)
            .SelectMany(static entry => entry.Groups.Select(static group => group.GroupId).DefaultIfEmpty(-1).Select(group => (entry.Use.WorkKey, group)))
            .Distinct().GroupBy(static place => place.WorkKey!, StringComparer.Ordinal)
            .ToDictionary(static work => work.Key, static work => work.Count(), StringComparer.Ordinal);

        var position = 0;
        foreach (var group in groups)
        {
            var others = typesOf[group.RawName].Where(type => type != group.ContentType).Distinct().OrderBy(TypeOrder).Select(BrowseViewModel.TypeName);
            yield return Row(group.ContentType, group.RawName, Number(++position), string.Join("; ", others), members[group.GroupId].ToList());
        }

        foreach (var loose in entries.Where(static entry => entry.Groups.Count == 0).GroupBy(static entry => entry.Item.ContentType).OrderBy(static type => TypeOrder(type.Key)))
        {
            yield return Row(loose.Key, NoGroup, null, null, loose.ToList());
        }

        IEnumerable<string?> Row(ContentType type, string name, string? place, string? alsoUsedFor, List<Entry> own)
        {
            var titles = own.Where(static entry => entry.Work is not null).Select(static entry => entry.Work!).DistinctBy(static work => work.Key).ToList();
            var years = own.Where(static entry => Year(entry) is not null).Select(static entry => Year(entry)!.Value).ToList();
            int Basis(ContentTypeBasis basis) => own.Count(entry => entry.Item.Basis == basis);
            int Outcome(EntryOutcome outcome) => own.Count(entry => entry.Use.Outcome == outcome);
            int Quality(VideoQuality quality) => own.Count(entry => entry.Work is not null && entry.Use.Quality == quality);
            string? Guide(Func<Entry, bool> which) => type != ContentType.Live ? null : guideKnown ? Number(own.Count(which)) : "Unknown";
            return
            [
                source, BrowseViewModel.TypeName(type), name, place, Number(own.Count), alsoUsedFor,
                Number(Basis(ContentTypeBasis.ProviderDeclared)), Number(Basis(ContentTypeBasis.UrlInferred)), Number(Basis(ContentTypeBasis.Defaulted)),
                Number(titles.Count), Number(titles.Count(work => placesOf[work.Key] == 1)), Number(own.Count(static entry => entry.Work is not null) - titles.Count),
                Number(own.Count(static entry => entry.Groups.Count > 1)),
                Number(Outcome(EntryOutcome.Event)), Number(Outcome(EntryOutcome.Heading)), Number(Outcome(EntryOutcome.Unreadable)),
                Number(titles.Count(static work => work.Kind == WorkKind.LocalChannel)),
                Number(Quality(VideoQuality.UHD)), Number(Quality(VideoQuality.FHD)), Number(Quality(VideoQuality.HD)), Number(Quality(VideoQuality.SD)), Number(Quality(VideoQuality.Unknown)),
                Top(own.Select(static entry => entry.Work?.Country)), Top(own.Select(static entry => entry.Item.Prefix)), Top(own.Select(static entry => entry.Work?.Network)),
                years.Count == 0 ? null : Number(years.Min()), years.Count == 0 ? null : Number(years.Max()),
                Number(own.Count(static entry => !string.IsNullOrWhiteSpace(entry.Item.TvgId))),
                Guide(static entry => entry.GuideRule is not null), Guide(static entry => entry.GuideRating == GuideText.Rating(Analysis.Guides.GuideRating.Full)),
                string.Join("; ", own.Where(static entry => entry.Use.Outcome == EntryOutcome.Heading).Select(static entry => entry.Name).Distinct(StringComparer.Ordinal).Take(MaxHeadings)),
                string.Join("; ", Samples(own.Where(static entry => entry.Use.Outcome != EntryOutcome.Heading).Select(static entry => entry.Name).ToList())),
            ];
        }
    }

    private static IEnumerable<IEnumerable<string?>> EntryRows(string source, List<Entry> entries, bool guideKnown)
    {
        yield return EntryHeader;
        foreach (var (item, use, work, groups, heading, rule, rating) in entries.OrderBy(static entry => TypeOrder(entry.Item.ContentType)).ThenBy(static entry => entry.Item.Ordinal))
        {
            var live = item.ContentType == ContentType.Live;
            yield return
            [
                source, BrowseViewModel.TypeName(item.ContentType), Basis(item.Basis),
                groups.Count == 0 ? NoGroup : groups[0].RawName, string.Join("; ", groups.Skip(1).Select(static group => group.RawName)), heading,
                Number(item.Ordinal), string.IsNullOrWhiteSpace(item.RawTitle) ? item.DisplayTitle : item.RawTitle,
                Outcome(use.Outcome), work is null ? null : Kind(work.Kind), use.WorkKey, work?.Country, work?.Network, work?.CallSign, work?.Feed ?? item.Feed, Number(work?.TimeShiftHours ?? item.TimeShiftHours),
                QualityName(work is null ? item.Quality : use.Quality), Number(item.Year ?? work?.Year), item.Prefix, item.RegionTags, item.BaseKey,
                item.TvgId, item.TvgName,
                !live ? null : guideKnown ? rule ?? "None" : "Unknown", rating, item.ContainerExtension,
                string.Join("; ", item.Attributes.Where(static pair => pair.Key is not ("group-title" or "tvg-name" or "tvg-id")).OrderBy(static pair => pair.Key, StringComparer.Ordinal).Select(static pair => $"{pair.Key}={pair.Value}")),
                CountTree.ContentName(use.Content), PlaceNames.Place(work?.Where.Place), PlaceNames.Language(work?.Where.Language),
            ];
        }
    }

    private static int? Year(Entry entry) => entry.Item.Year ?? entry.Work?.Year;

    private static int TypeOrder(ContentType type) => type switch { ContentType.Live => 0, ContentType.Vod => 1, ContentType.Series => 2, _ => 3 };

    private static string Basis(ContentTypeBasis basis) => basis switch
    {
        ContentTypeBasis.ProviderDeclared => "Provider",
        ContentTypeBasis.UrlInferred => "Address",
        _ => "Assumed",
    };

    private static string Outcome(EntryOutcome outcome) => outcome switch
    {
        EntryOutcome.Title => "Title",
        EntryOutcome.Copy => "Copy of a title",
        EntryOutcome.Heading => "Heading",
        EntryOutcome.Event => "Event slot",
        EntryOutcome.Unreadable => "Unreadable name",
        _ => "Unknown type",
    };

    private static string Kind(WorkKind kind) => Comparing.ComparisonText.Kind(kind);

    private static string QualityName(VideoQuality quality) => quality == VideoQuality.Unknown ? "not stated" : quality.ToString();

    private static string? Number(int? value) => value?.ToString(CultureInfo.InvariantCulture);

    /// <summary>The most common values with how many entries have each, such as "US 120; UK 3".</summary>
    private static string Top(IEnumerable<string?> values) => string.Join("; ", values.Where(static value => !string.IsNullOrWhiteSpace(value))
        .GroupBy(static value => value, StringComparer.Ordinal).OrderByDescending(static value => value.Count()).ThenBy(static value => value.Key, StringComparer.Ordinal)
        .Take(MaxTop).Select(static value => $"{value.Key} {Number(value.Count())}"));

    /// <summary>Names spread evenly over the group: the first ones alone are often all alike.</summary>
    private static IEnumerable<string> Samples(List<string> names) => names.Count <= MaxSamples
        ? names
        : Enumerable.Range(0, MaxSamples).Select(i => names[(int)((long)i * (names.Count - 1) / (MaxSamples - 1))]);
}
