using M3UAnalyzer.Domain.Epg;

namespace M3UAnalyzer.Data.Entities;

/// <summary>Facts about the guide read with one snapshot. Has no address: a guide address is a login.</summary>
public sealed class GuideEntity
{
    public string SnapshotId { get; set; } = string.Empty;
    public DateTime ReadUtc { get; set; }
    public long Bytes { get; set; }
    public int RawChannels { get; set; }
    public int ParsedChannels { get; set; }
    public int RawProgrammes { get; set; }
    public int ParsedProgrammes { get; set; }
    public int UnusableProgrammes { get; set; }
    public bool Truncated { get; set; }
    public int FingerprintVersion { get; set; }
}

public sealed class GuideChannelEntity
{
    public long Id { get; set; }
    public string SnapshotId { get; set; } = string.Empty;
    public string XmltvChannelId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public bool IsDeclared { get; set; }

    /// <summary>See <see cref="ProgrammePack"/>.</summary>
    public byte[] Programmes { get; set; } = [];
}

public sealed class GuideLinkEntity
{
    public long ItemId { get; set; }
    public long GuideChannelId { get; set; }
    public GuideLinkRule Rule { get; set; }
    public bool Approximate { get; set; }
}
