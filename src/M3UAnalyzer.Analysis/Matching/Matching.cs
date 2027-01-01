using M3UAnalyzer.Domain.Catalog;

namespace M3UAnalyzer.Analysis.Matching;

public enum WorkKind { Channel, LocalChannel, Movie, Series }

public enum MatchLevel
{
    Same,
    SameOtherQuality,
    Unsure,
    OnlyA,
    OnlyB,
}

/// <param name="TmdbId">The provider's movie-database id, or null.</param>
public sealed record MatchInput(long ItemId, ContentType ContentType, string Title, string? Group, string? TmdbId);

/// <summary>One channel, movie or series of one source: all its copies and qualities together.</summary>
public sealed record Work(
    string Key,
    WorkKind Kind,
    string Name,
    string? Group,
    VideoQuality Quality,
    int Copies,
    string NameKey,
    string? Country,
    int? Year,
    string? Feed,
    int? TimeShiftHours,
    string? CallSign,
    string? Network,
    string? TmdbId)
{
    /// <summary>What the provider says about country and language. For movies and series this is not part of the identity.</summary>
    public PlaceReading Where { get; init; } = PlaceReading.Unknown;

    /// <summary>Keys this channel had before countries were read better, if they differ.</summary>
    public IReadOnlyList<string> FormerKeys { get; init; } = [];

    /// <summary>Regular if any of its entries is.</summary>
    public ContentKind Content { get; init; }
}

public sealed record MatchResult(MatchLevel Level, Work? A, Work? B, string Reason, bool Confirmed = false)
{
    public WorkKind Kind => (A ?? B)!.Kind;
}

/// <summary>A person's answer about one pair, by <see cref="Work.Key"/>.</summary>
public sealed record MatchDecision(string KeyA, string KeyB, bool Confirmed);

/// <param name="Events">Live entries left out because each is one dated event.</param>
/// <param name="Headings">Live entries left out because they only head a list.</param>
/// <param name="Unreadable">Entries left out because nothing remains of the name.</param>
/// <param name="Entries">What became of every entry, in the order given.</param>
public sealed record WorkList(IReadOnlyList<Work> Works, int Events, int Headings, int Unreadable, IReadOnlyList<EntryUse> Entries);

/// <summary>What became of one entry. The first two belong to a work; the others were left out.</summary>
public enum EntryOutcome
{
    /// <summary>The first entry of its work, and the one the work is named after.</summary>
    Title,

    /// <summary>Another entry of a work that was already there.</summary>
    Copy,

    Heading,
    Event,
    Unreadable,
    UnknownType,
}

/// <param name="WorkKey">Null when the entry was left out.</param>
/// <param name="Quality">What this entry itself advertises. The work has the best of its entries.</param>
/// <param name="Content">What this entry itself is. The work is regular if any of its entries is.</param>
public readonly record struct EntryUse(long ItemId, string? WorkKey, EntryOutcome Outcome, VideoQuality Quality, ContentKind Content);
