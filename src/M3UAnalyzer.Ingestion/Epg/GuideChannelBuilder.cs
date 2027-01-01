using M3UAnalyzer.Domain.Epg;
using M3Undle.Core.Epg;

namespace M3UAnalyzer.Ingestion.Epg;

/// <summary>Turns a parsed guide, whole or in pieces, into the form that is stored. Titles and descriptions end here.</summary>
public sealed class GuideChannelBuilder
{
    private readonly Dictionary<string, string> _names = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<GuideProgramme>> _programmes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, uint> _fingerprints = new(StringComparer.Ordinal);
    private int _unusable;

    /// <summary>Every channel, declared or not, ordered by id, and how many programmes had unusable times.</summary>
    public static (IReadOnlyList<GuideChannelData> Channels, int Unusable) Build(EpgCatalogue catalogue)
    {
        var builder = new GuideChannelBuilder();
        builder.Add(catalogue);
        return builder.Finish();
    }

    public void Add(EpgCatalogue catalogue)
    {
        ArgumentNullException.ThrowIfNull(catalogue);

        foreach (var channel in catalogue.Channels)
        {
            _names.TryAdd(channel.XmltvChannelId, channel.DisplayName);
        }

        foreach (var (channelId, programmes) in catalogue.ProgrammesByChannel)
        {
            if (!_programmes.TryGetValue(channelId, out var kept))
            {
                _programmes.Add(channelId, kept = []);
            }

            foreach (var programme in programmes)
            {
                if (!ProgrammePack.CanPack(programme.StartUtc, programme.StopUtc))
                {
                    _unusable++;
                    continue;
                }

                if (!_fingerprints.TryGetValue(programme.Title, out var title))
                {
                    title = TitleFingerprint.Of(programme.Title);
                    _fingerprints.Add(programme.Title, title);
                }

                kept.Add(new GuideProgramme(programme.StartUtc, programme.StopUtc, title, !string.IsNullOrWhiteSpace(programme.Description)));
            }
        }
    }

    public (IReadOnlyList<GuideChannelData> Channels, int Unusable) Finish()
    {
        var channels = _names.Keys.Concat(_programmes.Keys).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)
            .Select(id => new GuideChannelData(
                id,
                _names.GetValueOrDefault(id, id),
                _names.ContainsKey(id),
                _programmes.GetValueOrDefault(id, []).OrderBy(static programme => programme.StartUtc).ToList()))
            .ToList();
        return (channels, _unusable);
    }
}
