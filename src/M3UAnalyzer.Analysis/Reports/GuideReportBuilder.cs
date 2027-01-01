using M3UAnalyzer.Analysis.Guides;
using M3UAnalyzer.Analysis.Matching;
using M3UAnalyzer.Analysis.Presentation;
using M3UAnalyzer.Domain.Epg;

namespace M3UAnalyzer.Analysis.Reports;

/// <param name="Title">Safe to show.</param>
public sealed record GuideReportEntry(long ItemId, string Title, string? Group);

/// <param name="Channel">Key of the linked guide channel.</param>
public readonly record struct GuideReportLink(long Channel, bool Approximate);

/// <summary>How many of a source's live channels have a usable guide. Event slots and headings are left out: they need none.</summary>
public static class GuideReportBuilder
{
    public const int MaxSamples = 5;

    private const string When = "Measured for the 24 hours after the guide was read, out of all live entries that are normal channels.";

    private static readonly (string Key, string Title, string Definition)[] Rows =
    [
        ("guide-full", "Full guide", $"Real programmes for the whole day, with no gap over 30 minutes. {When}"),
        ("guide-partial", "Partial guide", $"Some real programmes are still to come, but not for the whole day. {When}"),
        ("guide-filler", "Filler only", $"Listings that never say what is on, such as \"No Game Today\", \"To Be Announced\" or just the channel's name. {When}"),
        ("guide-old", "Out of date", $"Every listing had already ended. {When}"),
        ("guide-none", "No listings", $"No guide channel was found for the entry, or it is empty. {When}"),
        ("guide-unclear", "Guide unclear", $"Several guide channels fit, so none is counted. {When}"),
        ("guide-reach", "Guide reaches", "How far ahead the listings go, for the channel in the middle. Channels without real programmes are left out."),
    ];

    public static IReadOnlyList<OverviewCard> Build(
        DateTimeOffset readUtc,
        IReadOnlyDictionary<long, GuideChannelData> channels,
        IReadOnlyDictionary<long, GuideReportLink> links,
        IReadOnlyList<GuideReportEntry> liveEntries)
    {
        ArgumentNullException.ThrowIfNull(channels);
        ArgumentNullException.ThrowIfNull(links);
        ArgumentNullException.ThrowIfNull(liveEntries);

        var ratings = channels.ToDictionary(static channel => channel.Key, channel => GuideRater.Rate(channel.Value, readUtc));
        var found = Rows.ToDictionary(static row => row.Key, static _ => new List<GuideReportEntry>(), StringComparer.Ordinal);
        var reach = new List<TimeSpan>();
        var total = 0;
        var unlinked = 0;
        foreach (var entry in liveEntries)
        {
            var name = ChannelNameReader.Read(entry.Title, entry.Group);
            if (name.Skip != ChannelSkip.None || name.Key.Length == 0)
            {
                continue;
            }

            total++;
            var linked = links.TryGetValue(entry.ItemId, out var link);
            var rating = linked && !link.Approximate ? ratings[link.Channel] : null;
            unlinked += linked ? 0 : 1;
            found[linked && link.Approximate ? "guide-unclear" : Key(rating?.Rating ?? GuideRating.NoListings)].Add(entry);
            if (rating?.ReachesUtc is { } until)
            {
                reach.Add(until - readUtc);
            }
        }

        reach.Sort();
        return Rows.Select(row => new OverviewCard(row.Key, row.Title, row.Key == "guide-reach" ? Reach(reach) : Count(row.Key), row.Definition)
        {
            ItemIds = found[row.Key].Select(static entry => entry.ItemId).ToList(),
        }).ToList();

        MetricDisplay Count(string key)
        {
            var titles = found[key].Select(static entry => entry.Title).ToList();
            var samples = titles.Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxSamples).ToList();
            if (key == "guide-none" && titles.Count > 0)
            {
                samples.Insert(0, $"{DisplayFormatter.Count(unlinked)} without a guide channel, {DisplayFormatter.Count(titles.Count - unlinked)} with an empty one");
            }

            return new MetricDisplay(
                $"{DisplayFormatter.Count(titles.Count)} ({DisplayFormatter.Percent(titles.Count, total)})",
                titles.Count == 0 ? MetricKind.Zero : MetricKind.Value,
                samples.Count == 0 ? null : string.Join('\n', samples));
        }
    }

    /// <summary>For a source whose guide is not stored. Unknown is never zero.</summary>
    public static IReadOnlyList<OverviewCard> Unknown(string reason) =>
        Rows.Select(row => new OverviewCard(row.Key, row.Title, new MetricDisplay("Unknown", MetricKind.Unknown, reason), row.Definition)).ToList();

    private static MetricDisplay Reach(List<TimeSpan> sorted)
    {
        if (sorted.Count == 0)
        {
            return new MetricDisplay("Unknown", MetricKind.Unknown, "No channel has real programmes.");
        }

        var middle = sorted[sorted.Count / 2];
        return new MetricDisplay(
            middle < TimeSpan.FromHours(48) ? $"{(int)middle.TotalHours} hours ahead" : $"{(int)middle.TotalDays} days ahead",
            MetricKind.Value,
            null);
    }

    private static string Key(GuideRating rating) => rating switch
    {
        GuideRating.Full => "guide-full",
        GuideRating.Partial => "guide-partial",
        GuideRating.FillerOnly => "guide-filler",
        GuideRating.OutOfDate => "guide-old",
        _ => "guide-none",
    };
}
