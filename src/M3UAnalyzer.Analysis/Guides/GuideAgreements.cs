using M3UAnalyzer.Domain.Epg;

namespace M3UAnalyzer.Analysis.Guides;

public enum GuideAgreementKind
{
    Agree,

    /// <summary>They agree much better after moving one of them by a fixed time.</summary>
    Shifted,

    /// <summary>They agree part of the time.</summary>
    Partly,

    /// <summary>Little in common, moved or not. One may be wrong, or the languages differ.</summary>
    Different,

    /// <summary>The two hardly cover the same time, so nothing can be said.</summary>
    TooLittle,
}

/// <param name="Share">The part of the shared time with the same title, after moving by <paramref name="Shift"/>.</param>
/// <param name="Shift">How much later the second guide shows the same programmes. Zero unless <see cref="GuideAgreementKind.Shifted"/>.</param>
public readonly record struct GuideAgreement(GuideAgreementKind Kind, double Share, TimeSpan Shift);

/// <summary>
/// Compares what two guides say is on at the same time, by title fingerprint. Only a hint: it never changes a rating,
/// a result or a match, and it cannot say which guide is right.
/// </summary>
public static class GuideAgreements
{
    public static readonly TimeSpan MaxShift = TimeSpan.FromHours(12);
    public static readonly TimeSpan ShiftStep = TimeSpan.FromMinutes(30);

    /// <summary>Less shared time than this says nothing.</summary>
    public static readonly TimeSpan MinShared = TimeSpan.FromHours(4);

    public const double AgreeShare = 0.6;
    public const double DifferentShare = 0.2;

    /// <summary>From here on no shift is looked for. Below it, long programmes may overlap only because the shift is short.</summary>
    public const double SurelyAgreeShare = 0.9;

    /// <summary>How much better the moved guide must agree before a shift is reported.</summary>
    public const double ClearGain = 0.3;

    public static GuideAgreement Measure(GuideChannelData first, GuideChannelData second, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);

        // The second list is longer on both sides, so that moving it still leaves the whole window to compare.
        var one = Blocks(first, at, at + GuideRater.Window);
        var other = Blocks(second, at - MaxShift, at + GuideRater.Window + MaxShift);
        var still = Share(one, other, 0);
        if (still >= SurelyAgreeShare)
        {
            return new GuideAgreement(GuideAgreementKind.Agree, still.Value, TimeSpan.Zero);
        }

        var best = still ?? 0;
        var bestShift = TimeSpan.Zero;
        for (var shift = ShiftStep; shift <= MaxShift; shift += ShiftStep)
        {
            foreach (var moved in new[] { shift, -shift })
            {
                // Strictly better, so the smallest shift wins when a schedule repeats.
                if (Share(one, other, (long)moved.TotalSeconds) is { } share && share > best)
                {
                    (best, bestShift) = (share, moved);
                }
            }
        }

        if (bestShift != TimeSpan.Zero && best >= AgreeShare && best - (still ?? 0) >= ClearGain)
        {
            return new GuideAgreement(GuideAgreementKind.Shifted, best, bestShift);
        }

        return still is not { } shared
            ? new GuideAgreement(GuideAgreementKind.TooLittle, 0, TimeSpan.Zero)
            : new GuideAgreement(
                shared >= AgreeShare ? GuideAgreementKind.Agree : shared < DifferentShare ? GuideAgreementKind.Different : GuideAgreementKind.Partly,
                shared,
                TimeSpan.Zero);
    }

    /// <summary>The share of the common time with the same title when the second list is moved back. Null when too little is common.</summary>
    private static double? Share(List<Block> one, List<Block> other, long shift)
    {
        long common = 0;
        long same = 0;
        var j = 0;
        foreach (var block in one)
        {
            while (j < other.Count && other[j].Stop - shift <= block.Start)
            {
                j++;
            }

            for (var k = j; k < other.Count && other[k].Start - shift < block.Stop; k++)
            {
                var both = Math.Min(block.Stop, other[k].Stop - shift) - Math.Max(block.Start, other[k].Start - shift);
                common += both;
                same += other[k].Title == block.Title ? both : 0;
            }
        }

        return common < (long)MinShared.TotalSeconds ? null : (double)same / common;
    }

    /// <summary>The real programmes inside a period, in order. Where two overlap, the earlier one keeps the time.</summary>
    private static List<Block> Blocks(GuideChannelData channel, DateTimeOffset from, DateTimeOffset until)
    {
        var name = TitleFingerprint.Of(channel.Name);
        var (start, end) = (from.ToUnixTimeSeconds(), until.ToUnixTimeSeconds());
        var blocks = new List<Block>();
        foreach (var programme in channel.Programmes
            .Where(programme => programme.StopUtc > from && programme.StartUtc < until && !FillerTitles.IsFiller(programme.Title, name))
            .OrderBy(static programme => programme.StartUtc))
        {
            var begin = Math.Max(programme.StartUtc.ToUnixTimeSeconds(), start);
            var stop = Math.Min(programme.StopUtc.ToUnixTimeSeconds(), end);
            if (stop > begin)
            {
                blocks.Add(new Block(begin, stop, programme.Title));
                start = stop;
            }
        }

        return blocks;
    }

    private readonly record struct Block(long Start, long Stop, uint Title);
}
