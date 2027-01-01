using M3UAnalyzer.Analysis.Matching;
using M3UAnalyzer.Domain.Epg;

namespace M3UAnalyzer.Analysis.Guides;

/// <summary>
/// Links the live entries of ONE source to the channels of that source's own guide. Never used to decide that two
/// providers carry the same channel. Only looks up ids and names; it never compares an entry with the whole guide.
/// </summary>
public static class GuideLinker
{
    private enum Fit { No, Unclear, Yes }

    /// <summary>Returns at most one link per entry, in entry order. Entries without a guide channel are left out.</summary>
    public static IReadOnlyList<GuideLink> Link(IReadOnlyList<EpgChannelSummary> guide, IReadOnlyList<GuideCandidate> items)
    {
        ArgumentNullException.ThrowIfNull(guide);
        ArgumentNullException.ThrowIfNull(items);

        var channels = guide.Select(static channel => new GuideChannel(channel, Read(channel))).ToList();
        var byExactId = channels.ToLookup(static channel => channel.Summary.XmltvChannelId, StringComparer.Ordinal);
        var byId = channels.ToLookup(static channel => channel.Summary.XmltvChannelId, StringComparer.OrdinalIgnoreCase);
        var byName = channels.ToLookup(static channel => channel.Summary.DisplayName.Trim(), StringComparer.OrdinalIgnoreCase);
        var byReading = channels.Where(static channel => LookupKey(channel.Name).Length > 0)
            .ToLookup(static channel => LookupKey(channel.Name), StringComparer.Ordinal);

        var links = new List<GuideLink>();
        foreach (var item in items)
        {
            if (item.TvgId?.Trim() is { Length: > 0 } id && (byExactId[id].FirstOrDefault() ?? byId[id].FirstOrDefault()) is { } same)
            {
                links.Add(new GuideLink(item.ItemId, same.Summary.XmltvChannelId, GuideLinkRule.GuideId, false));
                continue;
            }

            var names = new[] { item.Title, item.TvgName }
                .Where(static name => !string.IsNullOrWhiteSpace(name))
                .Select(name => (Text: name!.Trim(), Reading: ChannelNameReader.Read(name, item.Group)))
                .ToList();
            var link = names.Select(name => Choose(item.ItemId, GuideLinkRule.SameName, name.Reading, byName[name.Text]))
                .Concat(names.Where(static name => LookupKey(name.Reading).Length > 0)
                    .Select(name => Choose(item.ItemId, GuideLinkRule.ReadName, name.Reading, byReading[LookupKey(name.Reading)])))
                .FirstOrDefault(static found => found is not null);
            if (link is not null)
            {
                links.Add(link);
            }
        }

        return links;
    }

    private static GuideLink? Choose(long itemId, GuideLinkRule rule, ChannelName name, IEnumerable<GuideChannel> candidates)
    {
        var fitting = candidates.Select(channel => (Channel: channel, Fit: Compare(name, channel.Name)))
            .Where(static candidate => candidate.Fit != Fit.No)
            .ToList();
        if (fitting.Count == 0)
        {
            return null;
        }

        var best = fitting.Max(static candidate => candidate.Fit);
        var chosen = fitting.Where(candidate => candidate.Fit == best).Select(static candidate => candidate.Channel).ToList();
        if (name.Country is not null && chosen.Any(channel => channel.Name.Country == name.Country))
        {
            chosen.RemoveAll(channel => channel.Name.Country != name.Country);
        }

        var first = chosen.OrderByDescending(static channel => channel.Summary.ProgrammeCount)
            .ThenBy(static channel => channel.Summary.XmltvChannelId, StringComparer.Ordinal)
            .First();

        // Several entries are fine only when they are one channel written twice ("CNN" and "CNN HD" of the same country).
        var oneChannel = chosen.Count == 1
            || first.Name.CallSign is not null
            || (first.Name.Country is not null && chosen.All(channel => channel.Name.Country == first.Name.Country));
        return new GuideLink(itemId, first.Summary.XmltvChannelId, rule, best == Fit.Unclear || !oneChannel);
    }

    private static Fit Compare(ChannelName item, ChannelName guide)
    {
        if (item.CallSign != guide.CallSign
            || item.TimeShiftHours != guide.TimeShiftHours
            || (item.Country is not null && guide.Country is not null && item.Country != guide.Country))
        {
            return Fit.No;
        }

        if (item.Feed == guide.Feed)
        {
            return Fit.Yes;
        }

        return (item.Feed is null || guide.Feed is null) && (item.Feed ?? guide.Feed) == "EAST" ? Fit.Unclear : Fit.No;
    }

    private static string LookupKey(ChannelName name) => name.CallSign ?? name.Key;

    /// <summary>Guide ids often end in the country: "cnn.us", "CNN.HD.us2".</summary>
    private static ChannelName Read(EpgChannelSummary channel)
    {
        var name = ChannelNameReader.Read(channel.DisplayName, null);
        var dot = channel.XmltvChannelId.LastIndexOf('.');
        return name.Country is null && dot >= 0
            ? name with { Country = Countries.Code(channel.XmltvChannelId[(dot + 1)..].TrimEnd("0123456789".ToCharArray())) }
            : name;
    }

    private sealed record GuideChannel(EpgChannelSummary Summary, ChannelName Name);
}
