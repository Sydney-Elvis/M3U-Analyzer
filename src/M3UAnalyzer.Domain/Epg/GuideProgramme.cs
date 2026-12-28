namespace M3UAnalyzer.Domain.Epg;

/// <summary>One programme as it is kept: when it runs and a fingerprint of its title, never the title itself.</summary>
public readonly record struct GuideProgramme(DateTimeOffset StartUtc, DateTimeOffset StopUtc, uint Title, bool HasDescription);

/// <summary>One guide channel with its programmes, ordered by start.</summary>
public sealed record GuideChannelData(string XmltvChannelId, string Name, bool IsDeclared, IReadOnlyList<GuideProgramme> Programmes);

/// <param name="ReadUtc">When the guide was downloaded. Comparisons are measured from this moment.</param>
/// <param name="UnusableProgrammes">Programmes that end before they start, or whose times cannot be stored.</param>
public sealed record GuideFacts(DateTime ReadUtc, long Bytes, EpgParseStats Stats, int UnusableProgrammes, int FingerprintVersion);
