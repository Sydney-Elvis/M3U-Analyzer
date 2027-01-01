using M3UAnalyzer.Domain.Catalog;

namespace M3UAnalyzer.Analysis.Matching;

/// <summary>Groups the entries of one source into works.</summary>
public static class WorkBuilder
{
    public static WorkList Build(IReadOnlyList<MatchInput> items)
    {
        ArgumentNullException.ThrowIfNull(items);

        var works = new Dictionary<string, Work>(StringComparer.Ordinal);
        var entries = new List<EntryUse>(items.Count);
        var events = 0;
        var headings = 0;
        var unreadable = 0;
        foreach (var item in items)
        {
            Work work;
            if (item.ContentType == ContentType.Live)
            {
                var channel = ChannelNameReader.Read(item.Title, item.Group);
                if (channel.Skip != ChannelSkip.None)
                {
                    events += channel.Skip == ChannelSkip.Event ? 1 : 0;
                    headings += channel.Skip == ChannelSkip.Heading ? 1 : 0;
                    entries.Add(new EntryUse(item.ItemId, null, channel.Skip == ChannelSkip.Event ? EntryOutcome.Event : EntryOutcome.Heading, VideoQuality.Unknown));
                    continue;
                }

                if (channel.Key.Length == 0)
                {
                    unreadable++;
                    entries.Add(new EntryUse(item.ItemId, null, EntryOutcome.Unreadable, VideoQuality.Unknown));
                    continue;
                }

                var key = channel.CallSign is { } call
                    ? $"local|{call}"
                    : $"live|{channel.Country}|{channel.Key}|{channel.Feed}|{channel.TimeShiftHours}";
                work = new Work(key, channel.CallSign is null ? WorkKind.Channel : WorkKind.LocalChannel, item.Title, item.Group, channel.Quality, 1,
                    channel.Key, channel.Country, null, channel.Feed, channel.TimeShiftHours, channel.CallSign, channel.Network, null);
            }
            else if (item.ContentType is ContentType.Vod or ContentType.Series)
            {
                var title = TitleReader.Read(item.Title);
                if (title.Key.Length == 0)
                {
                    unreadable++;
                    entries.Add(new EntryUse(item.ItemId, null, EntryOutcome.Unreadable, VideoQuality.Unknown));
                    continue;
                }

                var kind = item.ContentType == ContentType.Vod ? WorkKind.Movie : WorkKind.Series;
                var tmdb = item.TmdbId is { Length: > 0 } id && id != "0" ? id : null;
                work = new Work($"{kind}|{title.Key}|{title.Year}|{title.Country}", kind, item.Title, item.Group, title.Quality, 1,
                    title.Key, title.Country, title.Year, null, null, null, null, tmdb);
            }
            else
            {
                entries.Add(new EntryUse(item.ItemId, null, EntryOutcome.UnknownType, VideoQuality.Unknown));
                continue;
            }

            entries.Add(new EntryUse(item.ItemId, work.Key, works.ContainsKey(work.Key) ? EntryOutcome.Copy : EntryOutcome.Title, work.Quality));
            works[work.Key] = works.TryGetValue(work.Key, out var existing)
                ? existing with
                {
                    Copies = existing.Copies + 1,
                    Quality = work.Quality > existing.Quality ? work.Quality : existing.Quality,
                    TmdbId = existing.TmdbId ?? work.TmdbId,
                }
                : work;
        }

        return new WorkList([.. works.Values], events, headings, unreadable, entries);
    }
}
