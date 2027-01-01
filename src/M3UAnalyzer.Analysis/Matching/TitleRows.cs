namespace M3UAnalyzer.Analysis.Matching;

public sealed record RowSource(string SourceId, IReadOnlyList<Work> Works);

/// <summary>A person's answer about one pair of works. Which source comes first does not matter.</summary>
public sealed record RowDecision(string SourceA, string SourceB, string KeyA, string KeyB, bool Confirmed);

/// <summary>One match between two sources, given as positions in the list of sources: First holds Match.A, Second holds Match.B.</summary>
public sealed record RowLink(int First, int Second, MatchResult Match);

/// <summary>One channel, movie or series across all compared sources.</summary>
/// <param name="Cells">One per source, in the order asked for. Null when that source has no such work.</param>
/// <param name="Links">The matches that hold the row together.</param>
/// <param name="Near">Matches with works of other rows that could not be joined: "may also be…".</param>
/// <param name="Unsure">True unless every source in the row is surely the same work.</param>
public sealed record TitleRow(WorkKind Kind, IReadOnlyList<Work?> Cells, IReadOnlyList<RowLink> Links, IReadOnlyList<RowLink> Near, bool Unsure);

/// <summary>
/// Joins the pairwise results of <see cref="Matcher"/> into rows. It adds no matching rules. Sources are always
/// matched and joined in order of their id, so the order of the columns never changes a row.
/// </summary>
public static class TitleRows
{
    public const int MinSources = 2;
    public const int MaxSources = 4;

    public static IReadOnlyList<TitleRow> Build(IReadOnlyList<RowSource> sources, IReadOnlyList<RowDecision>? decisions = null)
    {
        ArgumentNullException.ThrowIfNull(sources);
        if (sources.Count is < MinSources or > MaxSources || sources.Select(static source => source.SourceId).Distinct(StringComparer.Ordinal).Count() != sources.Count)
        {
            throw new ArgumentException($"Give {MinSources} to {MaxSources} different sources.", nameof(sources));
        }

        decisions ??= [];
        var positions = Enumerable.Range(0, sources.Count).OrderBy(position => sources[position].SourceId, StringComparer.Ordinal).ToArray();
        var rowOf = new Dictionary<(int Source, string Key), Draft>();
        var drafts = new List<Draft>();
        foreach (var position in positions)
        {
            foreach (var work in sources[position].Works)
            {
                var draft = new Draft(work.Kind, new Work?[sources.Count]);
                draft.Cells[position] = work;
                drafts.Add(draft);
                rowOf.Add((position, work.Key), draft);
            }
        }

        var rejected = Rejected(sources, decisions);
        foreach (var link in Links(sources, positions, decisions))
        {
            var one = rowOf[(link.First, link.Match.A!.Key)];
            var other = rowOf[(link.Second, link.Match.B!.Key)];
            if (one != other)
            {
                if (!CanJoin(one, other, rejected))
                {
                    one.Near.Add(link);
                    other.Near.Add(link);
                    continue;
                }

                for (var position = 0; position < other.Cells.Length; position++)
                {
                    if (other.Cells[position] is { } work)
                    {
                        one.Cells[position] = work;
                        rowOf[(position, work.Key)] = one;
                    }
                }

                one.Links.AddRange(other.Links);
                one.Near.AddRange(other.Near);
                other.Joined = true;
            }

            one.Links.Add(link);
        }

        return drafts.Where(static draft => !draft.Joined)
            .Select(static draft => new TitleRow(draft.Kind, draft.Cells, draft.Links, draft.Near, IsUnsure(draft)))
            .ToList();
    }

    /// <summary>Every match of every pair, strongest first: confirmed, sure, unsure.</summary>
    private static IEnumerable<RowLink> Links(IReadOnlyList<RowSource> sources, int[] positions, IReadOnlyList<RowDecision> decisions)
    {
        var links = new List<RowLink>();
        for (var i = 0; i < positions.Length; i++)
        {
            for (var j = i + 1; j < positions.Length; j++)
            {
                var a = sources[positions[i]];
                var b = sources[positions[j]];
                var answers = decisions.Select(answer => answer.SourceA == a.SourceId && answer.SourceB == b.SourceId
                        ? new MatchDecision(answer.KeyA, answer.KeyB, answer.Confirmed)
                        : answer.SourceA == b.SourceId && answer.SourceB == a.SourceId
                            ? new MatchDecision(answer.KeyB, answer.KeyA, answer.Confirmed)
                            : null)
                    .OfType<MatchDecision>()
                    .ToList();
                links.AddRange(Matcher.Run(a.Works, b.Works, answers)
                    .Where(static match => match.A is not null && match.B is not null)
                    .Select(match => new RowLink(positions[i], positions[j], match)));
            }
        }

        // The sort keeps the order of equal links, and that follows the source ids.
        return links.OrderBy(static link => link.Match.Confirmed ? 0 : link.Match.Level == MatchLevel.Unsure ? 2 : 1)
            .ThenBy(static link => link.Match.A!.Key, StringComparer.Ordinal)
            .ThenBy(static link => link.Match.B!.Key, StringComparer.Ordinal);
    }

    private static HashSet<(int, string, int, string)> Rejected(IReadOnlyList<RowSource> sources, IReadOnlyList<RowDecision> decisions)
    {
        var positions = sources.Select(static (source, position) => (source.SourceId, position)).ToDictionary(static pair => pair.SourceId, static pair => pair.position, StringComparer.Ordinal);
        var result = new HashSet<(int, string, int, string)>();
        foreach (var answer in decisions.Where(static answer => !answer.Confirmed))
        {
            if (positions.TryGetValue(answer.SourceA, out var a) && positions.TryGetValue(answer.SourceB, out var b))
            {
                result.Add((a, answer.KeyA, b, answer.KeyB));
                result.Add((b, answer.KeyB, a, answer.KeyA));
            }
        }

        return result;
    }

    private static bool CanJoin(Draft one, Draft other, HashSet<(int, string, int, string)> rejected)
    {
        for (var i = 0; i < one.Cells.Length; i++)
        {
            if (one.Cells[i] is not { } mine)
            {
                continue;
            }

            for (var j = 0; j < other.Cells.Length; j++)
            {
                if (other.Cells[j] is { } theirs && (i == j || rejected.Contains((i, mine.Key, j, theirs.Key))))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>
    /// Sure means that every two sources in the row were matched with each other. A pair that was not is still fine
    /// when only a confirmed link connects the two: the person vouched for it.
    /// </summary>
    private static bool IsUnsure(Draft draft)
    {
        var present = Enumerable.Range(0, draft.Cells.Length).Where(position => draft.Cells[position] is not null).ToList();
        if (present.Count == 1)
        {
            return false;
        }

        var sure = draft.Links.Where(static link => link.Match.Level != MatchLevel.Unsure || link.Match.Confirmed).ToList();
        var all = Connected(draft.Cells.Length, sure);
        var withoutAnswers = Connected(draft.Cells.Length, sure.Where(static link => !link.Match.Confirmed));
        foreach (var one in present)
        {
            foreach (var other in present.Where(position => position > one))
            {
                var direct = sure.Any(link => (link.First == one && link.Second == other) || (link.First == other && link.Second == one));
                var vouched = all[one] == all[other] && withoutAnswers[one] != withoutAnswers[other];
                if (!direct && !vouched)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Gives every source a number; connected sources share one.</summary>
    private static int[] Connected(int count, IEnumerable<RowLink> links)
    {
        var part = Enumerable.Range(0, count).ToArray();
        foreach (var link in links)
        {
            var (from, to) = (part[link.Second], part[link.First]);
            for (var i = 0; i < count; i++)
            {
                part[i] = part[i] == from ? to : part[i];
            }
        }

        return part;
    }

    private sealed class Draft(WorkKind kind, Work?[] cells)
    {
        public WorkKind Kind { get; } = kind;

        public Work?[] Cells { get; } = cells;

        public List<RowLink> Links { get; } = [];

        public List<RowLink> Near { get; } = [];

        public bool Joined { get; set; }
    }
}
