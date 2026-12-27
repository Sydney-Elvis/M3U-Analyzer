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
    string? TmdbId);

public sealed record MatchResult(MatchLevel Level, Work? A, Work? B, string Reason, bool Confirmed = false)
{
    public WorkKind Kind => (A ?? B)!.Kind;
}

/// <summary>A person's answer about one pair, by <see cref="Work.Key"/>.</summary>
public sealed record MatchDecision(string KeyA, string KeyB, bool Confirmed);

/// <param name="Events">Live entries left out because each is one dated event.</param>
/// <param name="Headings">Live entries left out because they only head a list.</param>
/// <param name="Unreadable">Entries left out because nothing remains of the name.</param>
public sealed record WorkList(IReadOnlyList<Work> Works, int Events, int Headings, int Unreadable);
