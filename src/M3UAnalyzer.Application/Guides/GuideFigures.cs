using System.Globalization;
using System.Text;
using M3UAnalyzer.Analysis.Guides;
using M3UAnalyzer.Domain.Epg;
using M3UAnalyzer.Domain.Security;
using M3UAnalyzer.Ingestion.Epg;

namespace M3UAnalyzer.Application.Guides;

/// <param name="Channels">On how many guide channels the title appears.</param>
public sealed record RepeatedTitle(string Title, int Channels, int Programmes);

/// <summary>What one guide holds and how well it fits one catalog. Used to choose limits and the filler phrases.</summary>
/// <param name="Links">Live entries per rule, such as "GuideId" or "ReadName, approximate". "None" has no guide channel.</param>
/// <param name="NamedAfterChannel">Programmes whose title is just the name of their channel.</param>
/// <param name="RepeatedTitles">The titles found on the most channels, redacted and shortened.</param>
public sealed record GuideFigures(
    EpgParseStats Stats,
    int LiveEntries,
    IReadOnlyDictionary<string, int> Links,
    int NamedAfterChannel,
    IReadOnlyList<RepeatedTitle> RepeatedTitles)
{
    public const int MaxTitleLength = 80;

    public static GuideFigures Build(GuideContent guide, IReadOnlyList<GuideCandidate> items)
    {
        ArgumentNullException.ThrowIfNull(guide);
        return Build(guide, items, GuideLinker.Link(Summaries(guide), items));
    }

    public static GuideFigures Build(GuideContent guide, IReadOnlyList<GuideCandidate> items, IReadOnlyList<GuideLink> links)
    {
        ArgumentNullException.ThrowIfNull(guide);
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(links);

        var counts = links.GroupBy(static link => link.Approximate ? $"{link.Rule}, approximate" : link.Rule.ToString())
            .ToDictionary(static rule => rule.Key, static rule => rule.Count(), StringComparer.Ordinal);
        counts["None"] = items.Count - links.Count;
        var repeated = guide.RepeatedTitles.Select(static title => new RepeatedTitle(Shorten(title.Title), title.Channels, title.Programmes)).ToList();
        return new GuideFigures(guide.Stats, items.Count, counts, guide.NamedAfterChannel, repeated);
    }

    /// <summary>What linking needs to know about the guide channels.</summary>
    public static IReadOnlyList<EpgChannelSummary> Summaries(GuideContent guide)
    {
        ArgumentNullException.ThrowIfNull(guide);
        return guide.Channels.Select(static channel => new EpgChannelSummary(
            channel.XmltvChannelId,
            channel.Name,
            channel.IsDeclared,
            channel.Programmes.Count,
            channel.Programmes.Count == 0 ? null : channel.Programmes[0].StartUtc,
            channel.Programmes.Count == 0 ? null : channel.Programmes.Max(static programme => programme.StopUtc))).ToList();
    }

    /// <summary>The figures as text that can be passed on: the source's own name, but no address and no login.</summary>
    public string ToText(string sourceName, long bytes, TimeSpan duration)
    {
        var text = new StringBuilder();
        void Line(string line) => text.Append(line).Append('\n');
        static string N(double value, string format = "0") => value.ToString(format, CultureInfo.InvariantCulture);

        Line($"{sourceName}: {N(bytes / 1048576d, "0.0")} MB, {N(duration.TotalSeconds, "0.0")} s");
        Line($"  channels: {N(Stats.ParsedChannels)} read, {N(Stats.DroppedChannels)} dropped");
        Line($"  programmes: {N(Stats.ParsedProgrammes)} read, {N(Stats.DroppedProgrammes)} dropped, {N(NamedAfterChannel)} named after their channel");
        Line($"  cut off: {(Stats.DocumentTruncated ? "yes" : "no")}");
        Line($"  live entries: {N(LiveEntries)}");
        foreach (var (rule, count) in Links.OrderBy(static link => link.Key, StringComparer.Ordinal))
        {
            Line($"    {rule}: {N(count)}");
        }

        Line("  titles on the most channels (channels, programmes, title):");
        foreach (var title in RepeatedTitles)
        {
            Line($"    {N(title.Channels)}, {N(title.Programmes)}, {title.Title}");
        }

        return text.ToString();
    }

    private static string Shorten(string title)
    {
        var safe = TextRedactor.Redact(title)!.ReplaceLineEndings(" ");
        return safe.Length <= MaxTitleLength ? safe : safe[..MaxTitleLength] + "…";
    }
}
