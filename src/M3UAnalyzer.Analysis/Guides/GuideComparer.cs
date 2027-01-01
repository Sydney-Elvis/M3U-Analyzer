using M3UAnalyzer.Analysis.Matching;
using M3UAnalyzer.Domain.Epg;

namespace M3UAnalyzer.Analysis.Guides;

/// <param name="Channel">Key of the linked guide channel.</param>
public readonly record struct GuideCopyLink(long Channel, GuideLinkRule Rule, bool Approximate);

/// <summary>The stored guide of one source.</summary>
/// <param name="Links">By item id.</param>
public sealed record SourceGuide(DateTimeOffset ReadUtc, int FingerprintVersion, IReadOnlyDictionary<long, GuideChannelData> Channels, IReadOnlyDictionary<long, GuideCopyLink> Links);

/// <param name="Guide">Null when this source has no stored guide: unknown, not empty.</param>
public sealed record GuideSide(WorkList Works, SourceGuide? Guide);

/// <summary>The guide of one source's channel: that of its best copy.</summary>
/// <param name="Rating">Null when only unclear links were found.</param>
/// <param name="Channel">The guide channel behind the rating. Null without a sure link.</param>
/// <param name="CopiesWithGuide">How many of the channel's copies have a guide with real programmes to come.</param>
public sealed record GuideCell(ChannelGuideRating? Rating, long? Channel, GuideLinkRule? Rule, int Copies, int CopiesWithGuide)
{
    public bool IsApproximate => Rating is null;
}

public enum GuideVerdict
{
    /// <summary>One source has a better guide than every other.</summary>
    Better,

    Equal,

    /// <summary>With three or four sources: some share the first place, and others are worse.</summary>
    Shared,

    /// <summary>No source has a full or partial guide.</summary>
    Neither,

    /// <summary>Fewer than two sources have a guide that is known and clear.</summary>
    CannotCompare,

    /// <summary>It is not sure that the sources carry the same channel.</summary>
    UnsureMatch,

    OnlyOneSource,
}

/// <param name="Cells">One per source. Null when the source has no such channel, or its guide is unknown.</param>
/// <param name="Best">Positions of the sources with the best guide.</param>
/// <param name="Agreements">One for every two sources whose programmes could be compared.</param>
public sealed record GuideRow(GuideVerdict Verdict, IReadOnlyList<GuideCell?> Cells, IReadOnlyList<int> Best, IReadOnlyList<GuidePairAgreement> Agreements);

/// <summary>What two sources say about the same channel. Shift is how much later the second source's listings look.</summary>
public sealed record GuidePairAgreement(int First, int Second, GuideAgreement Agreement);

/// <param name="AtUtc">Every guide is rated from this moment: the latest of the download times.</param>
/// <param name="Rows">By position in the rows given. Null for movies and series.</param>
public sealed record GuideComparison(DateTimeOffset AtUtc, IReadOnlyList<GuideRow?> Rows);

/// <summary>Compares the guides of the channels that sources share. It never decides whether two channels are the same.</summary>
public static class GuideComparer
{
    /// <summary>Of two partial guides, one is better only when it covers this much more of the window.</summary>
    public static readonly TimeSpan ClearlyMore = TimeSpan.FromHours(2);

    /// <summary>Null when no source has a stored guide.</summary>
    public static GuideComparison? Compare(IReadOnlyList<GuideSide> sides, IReadOnlyList<TitleRow> rows)
    {
        ArgumentNullException.ThrowIfNull(sides);
        ArgumentNullException.ThrowIfNull(rows);
        var guides = sides.Select(static side => side.Guide).OfType<SourceGuide>().ToList();
        if (guides.Count == 0)
        {
            return null;
        }

        var at = guides.Max(static guide => guide.ReadUtc);
        var cells = sides.Select(side => side.Guide is { } guide ? Cells(side.Works, guide, at) : null).ToList();
        return new GuideComparison(at, rows.Select(row => Row(row, sides, cells, at)).ToList());
    }

    private static GuideRow? Row(TitleRow row, IReadOnlyList<GuideSide> sides, List<Dictionary<string, GuideCell>?> cells, DateTimeOffset at)
    {
        if (row.Kind is not (WorkKind.Channel or WorkKind.LocalChannel))
        {
            return null;
        }

        var found = row.Cells.Select((work, side) => work is null ? null : cells[side]?[work.Key]).ToList();
        if (row.Cells.Count(static work => work is not null) < 2)
        {
            return new GuideRow(GuideVerdict.OnlyOneSource, found, [], []);
        }

        if (row.Unsure)
        {
            return new GuideRow(GuideVerdict.UnsureMatch, found, [], []);
        }

        var known = new List<(int Side, ChannelGuideRating Rating)>();
        for (var side = 0; side < found.Count; side++)
        {
            if (found[side]?.Rating is { } rating)
            {
                known.Add((side, rating));
            }
        }

        if (known.Count < 2)
        {
            return new GuideRow(GuideVerdict.CannotCompare, found, [], []);
        }

        var agreements = Agreements(found, sides, at);
        if (known.All(static one => !IsUseful(one.Rating)))
        {
            return new GuideRow(GuideVerdict.Neither, found, [], agreements);
        }

        var best = known.Where(one => !known.Any(other => Beats(other.Rating, one.Rating))).Select(static one => one.Side).ToList();
        var verdict = best.Count == 1 ? GuideVerdict.Better : best.Count == known.Count ? GuideVerdict.Equal : GuideVerdict.Shared;
        return new GuideRow(verdict, found, best, agreements);
    }

    private static List<GuidePairAgreement> Agreements(List<GuideCell?> cells, IReadOnlyList<GuideSide> sides, DateTimeOffset at)
    {
        var result = new List<GuidePairAgreement>();
        for (var i = 0; i < cells.Count; i++)
        {
            for (var j = i + 1; j < cells.Count; j++)
            {
                if (Programmes(i) is { } first && Programmes(j) is { } second && sides[i].Guide?.FingerprintVersion == sides[j].Guide?.FingerprintVersion)
                {
                    result.Add(new GuidePairAgreement(i, j, GuideAgreements.Measure(first, second, at)));
                }
            }
        }

        return result;

        GuideChannelData? Programmes(int side) =>
            cells[side] is { Rating: { } rating, Channel: { } channel } && IsUseful(rating) ? sides[side].Guide?.Channels[channel] : null;
    }

    private static bool IsUseful(ChannelGuideRating rating) => rating.Rating is GuideRating.Full or GuideRating.Partial;

    private static bool Beats(ChannelGuideRating one, ChannelGuideRating other)
    {
        if (!IsUseful(one))
        {
            return false;
        }

        if (!IsUseful(other))
        {
            return true;
        }

        return one.Rating != other.Rating
            ? one.Rating == GuideRating.Full
            : one.Rating == GuideRating.Partial && one.Covered - other.Covered >= ClearlyMore;
    }

    /// <summary>The best copy of every channel, by work key.</summary>
    private static Dictionary<string, GuideCell> Cells(WorkList works, SourceGuide guide, DateTimeOffset at)
    {
        var ratings = new Dictionary<long, ChannelGuideRating>();
        var nothing = new ChannelGuideRating(GuideRating.NoListings, [], [], TimeSpan.Zero, null);
        var result = new Dictionary<string, GuideCell>(StringComparer.Ordinal);
        var unclear = new HashSet<string>(StringComparer.Ordinal);
        foreach (var work in works.Works.Where(static work => work.Kind is WorkKind.Channel or WorkKind.LocalChannel))
        {
            result.Add(work.Key, new GuideCell(nothing, null, null, work.Copies, 0));
        }

        foreach (var entry in works.Entries)
        {
            if (entry.WorkKey is not { } key || !result.TryGetValue(key, out var best) || !guide.Links.TryGetValue(entry.ItemId, out var link))
            {
                continue;
            }

            if (link.Approximate)
            {
                unclear.Add(key);
                continue;
            }

            if (!ratings.TryGetValue(link.Channel, out var rating))
            {
                ratings.Add(link.Channel, rating = GuideRater.Rate(guide.Channels[link.Channel], at));
            }

            var withGuide = best.CopiesWithGuide + (IsUseful(rating) ? 1 : 0);
            var better = best.Channel is null || best.Rating is not { } shown || rating.Rating < shown.Rating || (rating.Rating == shown.Rating && rating.Covered > shown.Covered);
            result[key] = better
                ? best with { Rating = rating, Channel = link.Channel, Rule = link.Rule, CopiesWithGuide = withGuide }
                : best with { CopiesWithGuide = withGuide };
        }

        // A copy that may have a guide is not the same as no guide.
        foreach (var key in unclear)
        {
            if (result[key].Rating?.Rating == GuideRating.NoListings)
            {
                result[key] = result[key] with { Rating = null, Channel = null, Rule = null };
            }
        }

        return result;
    }
}
