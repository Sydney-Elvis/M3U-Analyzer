namespace M3UAnalyzer.Domain.Epg;

/// <summary>A live entry of one source, offered for linking to that source's own guide.</summary>
public sealed record GuideCandidate(long ItemId, string? Title, string? Group, string? TvgId, string? TvgName);

/// <summary>Which rule found the guide channel, strongest first.</summary>
public enum GuideLinkRule
{
    /// <summary>The entry and the guide channel have the same id.</summary>
    GuideId,

    /// <summary>The names are written the same.</summary>
    SameName,

    /// <summary>The names are written differently but say the same channel.</summary>
    ReadName,
}

/// <param name="Approximate">True when several guide channels fit or a detail is unclear. Never count it as covered.</param>
public sealed record GuideLink(long ItemId, string GuideChannelId, GuideLinkRule Rule, bool Approximate);
