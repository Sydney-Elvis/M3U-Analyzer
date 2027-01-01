using M3UAnalyzer.Domain.Epg;

namespace M3UAnalyzer.Analysis.Guides;

public enum GuideRating
{
    /// <summary>Real programmes run through the whole window without a long gap.</summary>
    Full,

    /// <summary>Something real is still to come, but not a full window.</summary>
    Partial,

    /// <summary>Listings are still to come, but none says what is on.</summary>
    FillerOnly,

    /// <summary>Every listing has ended.</summary>
    OutOfDate,

    NoListings,
}

public readonly record struct GuidePeriod(DateTimeOffset StartUtc, DateTimeOffset StopUtc)
{
    public TimeSpan Length => StopUtc - StartUtc;
}

/// <param name="Gaps">Parts of the window longer than <see cref="GuideRater.MaxGap"/> without a real programme.</param>
/// <param name="Overlaps">Parts of the window where two real programmes run at once.</param>
/// <param name="Covered">How much of the window real programmes fill.</param>
/// <param name="ReachesUtc">When the last real programme ends. Null when none is still to come.</param>
public sealed record ChannelGuideRating(
    GuideRating Rating,
    IReadOnlyList<GuidePeriod> Gaps,
    IReadOnlyList<GuidePeriod> Overlaps,
    TimeSpan Covered,
    DateTimeOffset? ReachesUtc);

/// <summary>Rates the listings of one guide channel for the time after a given moment.</summary>
public static class GuideRater
{
    public static readonly TimeSpan Window = TimeSpan.FromHours(24);
    public static readonly TimeSpan MaxGap = TimeSpan.FromMinutes(30);

    public static ChannelGuideRating Rate(GuideChannelData channel, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(channel);

        if (channel.Programmes.Count == 0)
        {
            return Without(GuideRating.NoListings);
        }

        var coming = channel.Programmes.Where(programme => programme.StopUtc > at).ToList();
        if (coming.Count == 0)
        {
            return Without(GuideRating.OutOfDate);
        }

        var name = TitleFingerprint.Of(channel.Name);
        var real = coming.Where(programme => !FillerTitles.IsFiller(programme.Title, name)).OrderBy(static programme => programme.StartUtc).ToList();
        if (real.Count == 0)
        {
            return Without(GuideRating.FillerOnly);
        }

        var end = at + Window;
        var cursor = at;
        var missing = TimeSpan.Zero;
        var gaps = new List<GuidePeriod>();
        var overlaps = new List<GuidePeriod>();
        var first = true;
        foreach (var programme in real.TakeWhile(programme => programme.StartUtc < end))
        {
            var stop = programme.StopUtc < end ? programme.StopUtc : end;
            if (programme.StartUtc > cursor)
            {
                Miss(programme.StartUtc);
            }
            else if (!first && programme.StartUtc < cursor)
            {
                var start = programme.StartUtc > at ? programme.StartUtc : at;
                var both = stop < cursor ? stop : cursor;
                if (both > start)
                {
                    overlaps.Add(new GuidePeriod(start, both));
                }
            }

            cursor = stop > cursor ? stop : cursor;
            first = false;
        }

        if (cursor < end)
        {
            Miss(end);
        }

        return new ChannelGuideRating(
            gaps.Count == 0 ? GuideRating.Full : GuideRating.Partial,
            gaps,
            overlaps,
            Window - missing,
            real.Max(static programme => programme.StopUtc));

        void Miss(DateTimeOffset until)
        {
            missing += until - cursor;
            if (until - cursor > MaxGap)
            {
                gaps.Add(new GuidePeriod(cursor, until));
            }
        }
    }

    private static ChannelGuideRating Without(GuideRating rating) => new(rating, [], [], TimeSpan.Zero, null);
}
