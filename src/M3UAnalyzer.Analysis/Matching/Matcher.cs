using M3UAnalyzer.Domain.Catalog;

namespace M3UAnalyzer.Analysis.Matching;

/// <summary>
/// Pairs the works of two sources. Candidates are found by looking up names, call signs and database ids, never by
/// comparing everything with everything. Each work is used at most once, strongest evidence first.
/// </summary>
public static class Matcher
{
    /// <summary>A database id on more works than this is a placeholder, not an identity.</summary>
    public const int MaxWorksPerTmdbId = 6;

    private const int StrongSame = 3;
    private const int PlainSame = 2;
    private const int Doubtful = 1;

    public static IReadOnlyList<MatchResult> Run(IReadOnlyList<Work> a, IReadOnlyList<Work> b, IReadOnlyList<MatchDecision>? decisions = null)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);

        var idsA = TrustedIds(a);
        var idsB = TrustedIds(b);
        var byName = b.ToLookup(static work => (Family(work.Kind), work.CallSign ?? work.NameKey));
        var byId = b.Where(work => work.TmdbId is not null && idsB.Contains((work.Kind, work.TmdbId)))
            .ToLookup(static work => (work.Kind, work.TmdbId!));
        var byKeyB = b.ToDictionary(static work => work.Key, StringComparer.Ordinal);

        var rejected = new HashSet<(string, string)>();
        var confirmed = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var decision in decisions ?? [])
        {
            if (decision.Confirmed)
            {
                confirmed[decision.KeyA] = decision.KeyB;
            }
            else
            {
                rejected.Add((decision.KeyA, decision.KeyB));
            }
        }

        var matches = new List<MatchResult>();
        var usedA = new HashSet<string>(StringComparer.Ordinal);
        var usedB = new HashSet<string>(StringComparer.Ordinal);
        foreach (var work in a)
        {
            if (confirmed.TryGetValue(work.Key, out var key) && byKeyB.TryGetValue(key, out var other) && usedB.Add(other.Key))
            {
                usedA.Add(work.Key);
                matches.Add(new MatchResult(Level(work, other), work, other, "You confirmed this match.", true));
            }
        }

        var candidates = new List<(int Strength, Work A, Work B, string Reason)>();
        foreach (var work in a.Where(work => !usedA.Contains(work.Key)))
        {
            var trusted = work.TmdbId is not null && idsA.Contains((work.Kind, work.TmdbId));
            var others = byName[(Family(work.Kind), work.CallSign ?? work.NameKey)];
            if (trusted)
            {
                others = others.Concat(byId[(work.Kind, work.TmdbId!)]).Distinct();
            }

            foreach (var other in others)
            {
                if (rejected.Contains((work.Key, other.Key)))
                {
                    continue;
                }

                var sameId = trusted && work.TmdbId == other.TmdbId && idsB.Contains((other.Kind, other.TmdbId!));
                var verdict = work.Kind is WorkKind.Movie or WorkKind.Series ? Titles(work, other, sameId) : Channels(work, other);
                if (verdict is { } found)
                {
                    candidates.Add((found.Strength, work, other, found.Reason));
                }
            }
        }

        foreach (var (strength, first, second, reason) in candidates
            .OrderByDescending(static candidate => candidate.Strength)
            .ThenBy(static candidate => candidate.A.Key, StringComparer.Ordinal)
            .ThenBy(static candidate => candidate.B.Key, StringComparer.Ordinal))
        {
            if (usedA.Contains(first.Key) || usedB.Contains(second.Key))
            {
                continue;
            }

            usedA.Add(first.Key);
            usedB.Add(second.Key);
            matches.Add(new MatchResult(strength == Doubtful ? MatchLevel.Unsure : Level(first, second), first, second, reason));
        }

        matches.AddRange(a.Where(work => !usedA.Contains(work.Key)).Select(static work => new MatchResult(MatchLevel.OnlyA, work, null, "Nothing like it in the other source.")));
        matches.AddRange(b.Where(work => !usedB.Contains(work.Key)).Select(static work => new MatchResult(MatchLevel.OnlyB, null, work, "Nothing like it in the other source.")));
        return matches;
    }

    /// <summary>Advertised quality differs when both say and disagree, or only one offers 4K.</summary>
    public static bool QualityDiffers(Work a, Work b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        return a.Quality != b.Quality
            && ((a.Quality != VideoQuality.Unknown && b.Quality != VideoQuality.Unknown) || a.Quality == VideoQuality.UHD || b.Quality == VideoQuality.UHD);
    }

    private static MatchLevel Level(Work a, Work b) => QualityDiffers(a, b) ? MatchLevel.SameOtherQuality : MatchLevel.Same;

    private static (int Strength, string Reason)? Channels(Work a, Work b)
    {
        if (a.CallSign is not null || b.CallSign is not null)
        {
            if (a.CallSign != b.CallSign)
            {
                return null;
            }

            return a.Network is null || b.Network is null || a.Network == b.Network
                ? (StrongSame, $"Same station, {a.CallSign}.")
                : (Doubtful, $"Same call sign {a.CallSign}, but one says {a.Network} and the other {b.Network}.");
        }

        if (a.TimeShiftHours != b.TimeShiftHours || (a.Country is not null && b.Country is not null && a.Country != b.Country))
        {
            return null;
        }

        if (a.Feed != b.Feed)
        {
            return (a.Feed ?? b.Feed) == "EAST" && (a.Feed is null || b.Feed is null)
                ? (Doubtful, "Same name; one is marked East and the other names no feed.")
                : null;
        }

        if (a.Country == b.Country)
        {
            return a.Country is null ? (PlainSame, "Same name.") : (StrongSame, $"Same name and country ({a.Country}).");
        }

        return (Doubtful, "Same name, but only one source says which country.");
    }

    private static (int Strength, string Reason)? Titles(Work a, Work b, bool sameId)
    {
        var sameName = a.NameKey == b.NameKey;
        var countries = a.Country is not null && b.Country is not null && a.Country != b.Country;
        int? apart = a.Year is { } first && b.Year is { } second ? Math.Abs(first - second) : null;
        var idsDiffer = a.TmdbId is not null && b.TmdbId is not null && a.TmdbId != b.TmdbId;

        if (sameId)
        {
            if (!countries && (sameName || apart is 0 or 1))
            {
                return (StrongSame, sameName ? "Same database id and name." : "Same database id and year; the names are written differently.");
            }

            return (Doubtful, "Same database id, but the name, year or country differs.");
        }

        if (!sameName || countries || apart > 1)
        {
            return null;
        }

        if (apart == 1)
        {
            return (Doubtful, "Same name, but the years differ by one.");
        }

        if (apart is null && (a.Year is not null || b.Year is not null))
        {
            return (Doubtful, "Same name, but only one source gives a year.");
        }

        if (idsDiffer)
        {
            return (Doubtful, "Same name and year, but different database ids.");
        }

        return (PlainSame, apart == 0 ? "Same name and year." : "Same name; neither gives a year.");
    }

    private static int Family(WorkKind kind) => kind == WorkKind.LocalChannel ? (int)WorkKind.Channel : (int)kind;

    private static HashSet<(WorkKind, string)> TrustedIds(IReadOnlyList<Work> works) =>
        works.Where(static work => work.TmdbId is not null)
            .GroupBy(static work => (work.Kind, work.TmdbId!))
            .Where(static set => set.Count() <= MaxWorksPerTmdbId)
            .Select(static set => set.Key)
            .ToHashSet();
}
