using M3UAnalyzer.Analysis.Guides;
using M3UAnalyzer.Application.ViewModels;
using M3UAnalyzer.Data.Catalog;
using M3UAnalyzer.Domain.Epg;

namespace M3UAnalyzer.Application.Guides;

/// <summary>How guide results are worded, on screen and in the export.</summary>
public static class GuideText
{
    public const string Unclear = "Unclear";

    public static string Rating(GuideRating rating) => rating switch
    {
        GuideRating.Full => "Full guide",
        GuideRating.Partial => "Partial guide",
        GuideRating.FillerOnly => "Filler only",
        GuideRating.OutOfDate => "Out of date",
        _ => "No listings",
    };

    public static string Rule(GuideLinkRule rule) => rule switch
    {
        GuideLinkRule.GuideId => "Same guide id",
        GuideLinkRule.SameName => "Same name",
        _ => "Same channel, name written differently",
    };

    public static string Reach(ChannelGuideRating rating, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(rating);
        return rating.ReachesUtc is { } until ? $"{Hours(until - at)} ahead" : string.Empty;
    }

    /// <summary>The longest part of the 24 hours without a real programme. Empty when no gap is over 30 minutes.</summary>
    public static string LongestGap(ChannelGuideRating rating)
    {
        ArgumentNullException.ThrowIfNull(rating);
        return rating.Gaps.Count == 0 ? string.Empty : Hours(rating.Gaps.Max(static gap => gap.Length));
    }

    /// <summary>"5 hours", "1.5 hours" or "30 minutes".</summary>
    public static string Hours(TimeSpan time)
    {
        var rounded = TimeSpan.FromMinutes(Math.Round(time.TotalMinutes));
        return rounded < TimeSpan.FromHours(1)
            ? $"{rounded.TotalMinutes:0} minutes"
            : $"{rounded.TotalHours.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)} {(rounded.TotalHours is >= 0.95 and < 1.05 ? "hour" : "hours")}";
    }

    /// <summary>One sentence about what two guides say at the same time.</summary>
    public static string Agreement(GuideAgreement agreement, string first, string second) => agreement.Kind switch
    {
        GuideAgreementKind.Agree => $"{first} and {second} list the same programmes.",
        GuideAgreementKind.Shifted => $"{second}'s listings look {Hours(agreement.Shift.Duration())} {(agreement.Shift > TimeSpan.Zero ? "later" : "earlier")} than {first}'s.",
        GuideAgreementKind.Partly => $"{first} and {second} list the same programme {agreement.Share * 100:0}% of the time.",
        GuideAgreementKind.Different => $"{first} and {second} list different programmes. One may be wrong, or the languages differ.",
        _ => $"{first} and {second} cover too little of the same time to compare their programmes.",
    };

    /// <summary>The lines for one live entry. Measured from when the guide was read, as on the Overview page.</summary>
    public static IReadOnlyList<DetailLine> Describe(ItemGuide guide)
    {
        ArgumentNullException.ThrowIfNull(guide);
        if (guide.ReadUtc is not { } read)
        {
            return [new DetailLine("Guide", "Unknown. This source's guide was not read.")];
        }

        if (guide is not { Channel: { } channel, Rule: { } rule })
        {
            return [new DetailLine("Guide", "No guide channel was found for this entry.")];
        }

        var lines = new List<DetailLine>
        {
            new("Guide channel", channel.Name),
            new("Guide matched by", Rule(rule)),
        };
        if (guide.Approximate)
        {
            lines.Add(new DetailLine("Guide rating", $"{Unclear}. Several guide channels fit, so this one is not counted."));
            return lines;
        }

        var at = new DateTimeOffset(read, TimeSpan.Zero);
        var rating = GuideRater.Rate(channel, at);
        lines.Add(new DetailLine("Guide rating", $"{Rating(rating.Rating)} (24 hours after the guide was read)"));
        lines.Add(new DetailLine("Guide reaches", Reach(rating, at)));
        lines.Add(new DetailLine("Longest gap in the guide", LongestGap(rating)));
        return lines;
    }
}
