using System.Text;
using System.Xml;
using M3UAnalyzer.Domain.Epg;
using M3Undle.Core.Epg;

namespace M3UAnalyzer.Ingestion.Epg;

/// <param name="Channels">On how many guide channels the title appears.</param>
public sealed record TitleCount(string Title, int Channels, int Programmes);

/// <summary>A guide in the form that is stored, with its most repeated titles to help recognise filler.</summary>
/// <param name="NamedAfterChannel">Programmes whose title is just the name of their channel.</param>
/// <param name="RepeatedTitles">Titles found on more than one channel, most channels first. Not redacted: never store or show them as they are.</param>
public sealed record GuideContent(
    IReadOnlyList<GuideChannelData> Channels,
    EpgParseStats Stats,
    int UnusableProgrammes,
    int NamedAfterChannel,
    IReadOnlyList<TitleCount> RepeatedTitles);

/// <summary>
/// Reads a guide of any size. Core's parser wants the whole guide as one text, which takes gigabytes for a large one,
/// so it is given a few thousand elements at a time.
/// </summary>
public static class GuideStreamReader
{
    public const int DefaultBatch = 2000;
    public const int MaxTitles = 40;

    /// <summary>Never throws on bad XML: it returns what came before it, marked as truncated.</summary>
    /// <param name="progress">Receives the number of programmes read so far.</param>
    public static GuideContent Read(Stream stream, IProgress<int>? progress, CancellationToken cancellationToken, int batchSize = DefaultBatch)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchSize);

        var state = new Reading();
        var batch = new StringBuilder();
        var inBatch = 0;
        var truncated = false;
        try
        {
            using var reader = XmlReader.Create(stream, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Ignore,
                IgnoreComments = true,
                IgnoreWhitespace = true,
            });
            reader.MoveToContent();
            while (!reader.EOF)
            {
                if (reader.NodeType != XmlNodeType.Element || reader.Name is not ("channel" or "programme"))
                {
                    reader.Read();
                    continue;
                }

                if (reader.Name == "channel")
                {
                    state.RawChannels++;
                }
                else
                {
                    state.RawProgrammes++;
                }

                // Also moves to the next element.
                batch.Append(reader.ReadOuterXml());
                if (++inBatch == batchSize)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    Flush();
                    progress?.Report(state.RawProgrammes);
                }
            }
        }
        catch (XmlException)
        {
            truncated = true;
        }

        cancellationToken.ThrowIfCancellationRequested();
        Flush();
        return state.Finish(truncated);

        void Flush()
        {
            if (inBatch > 0)
            {
                state.Add(new XmltvParser().Parse("guide", $"<tv>{batch}</tv>"));
                batch.Clear();
                inBatch = 0;
            }
        }
    }

    private sealed class Reading
    {
        private readonly GuideChannelBuilder _builder = new();
        private readonly Dictionary<string, int> _titleIds = new(StringComparer.OrdinalIgnoreCase);
        private readonly List<(string Title, int Channels, int Programmes)> _titles = [];
        private readonly Dictionary<string, int> _channelIds = new(StringComparer.Ordinal);
        private readonly HashSet<(int Title, int Channel)> _seen = [];
        private int _parsedChannels;
        private int _parsedProgrammes;

        public int RawChannels { get; set; }

        public int RawProgrammes { get; set; }

        public void Add(EpgCatalogue catalogue)
        {
            _builder.Add(catalogue);
            _parsedChannels += catalogue.Channels.Count;
            foreach (var (channelId, programmes) in catalogue.ProgrammesByChannel)
            {
                _parsedProgrammes += programmes.Count;
                if (!_channelIds.TryGetValue(channelId, out var channel))
                {
                    _channelIds.Add(channelId, channel = _channelIds.Count);
                }

                foreach (var programme in programmes)
                {
                    if (!_titleIds.TryGetValue(programme.Title, out var title))
                    {
                        _titleIds.Add(programme.Title, title = _titles.Count);
                        _titles.Add((programme.Title, 0, 0));
                    }

                    var known = _titles[title];
                    _titles[title] = (known.Title, known.Channels + (_seen.Add((title, channel)) ? 1 : 0), known.Programmes + 1);
                }
            }
        }

        public GuideContent Finish(bool truncated)
        {
            var (channels, unusable) = _builder.Finish();
            var namedAfterChannel = channels.Sum(static channel =>
            {
                var name = TitleFingerprint.Of(channel.Name);
                return name == TitleFingerprint.Nothing ? 0 : channel.Programmes.Count(programme => programme.Title == name);
            });
            var repeated = _titles.Where(static title => title.Channels > 1)
                .OrderByDescending(static title => title.Channels)
                .ThenBy(static title => title.Title, StringComparer.OrdinalIgnoreCase)
                .Take(MaxTitles)
                .Select(static title => new TitleCount(title.Title, title.Channels, title.Programmes))
                .ToList();
            return new GuideContent(channels, new EpgParseStats(RawChannels, _parsedChannels, RawProgrammes, _parsedProgrammes, truncated), unusable, namedAfterChannel, repeated);
        }
    }
}
