using M3UAnalyzer.Analysis.Counts;
using M3UAnalyzer.Analysis.Guides;
using M3UAnalyzer.Analysis.Interests;
using M3UAnalyzer.Analysis.Matching;
using M3UAnalyzer.Application.Counts;
using M3UAnalyzer.Data.Catalog;
using M3UAnalyzer.Domain.Imports;
using M3UAnalyzer.Domain.Sources;

namespace M3UAnalyzer.Application.Comparing;

/// <param name="Imported">The sections this source really has. What it holds in any other section is unknown.</param>
/// <param name="Guide">Null when no guide is stored: unknown, not empty.</param>
public sealed record ComparisonSide(SourceSummary Source, CountCatalog Catalog, IReadOnlySet<CatalogSection> Imported, SourceGuide? Guide)
{
    public WorkList Works => Catalog.List;

    public bool Knows(WorkKind kind) => Imported.Contains(kind switch
    {
        WorkKind.Movie => CatalogSection.Vod,
        WorkKind.Series => CatalogSection.Series,
        _ => CatalogSection.Live,
    });
}

/// <param name="Guide">Null for movies and series, and when no source has a guide.</param>
public sealed record ComparedRow(TitleRow Row, GuideRow? Guide)
{
    public string Name => Row.Cells.First(static work => work is not null)?.Name ?? string.Empty;

    public int Present => Row.Cells.Count(static work => work is not null);

    public bool OtherQuality
    {
        get
        {
            var works = Row.Cells.OfType<Work>().ToList();
            return works.Count > 1 && works.Any(one => works.Any(other => Matcher.QualityDiffers(one, other)));
        }
    }

    /// <summary>One source that says it is mine is enough: the others have the same title and only say less.</summary>
    public Interest Judge(PickSet picks)
    {
        ArgumentNullException.ThrowIfNull(picks);
        var result = Interest.Other;
        foreach (var work in Row.Cells)
        {
            switch (work is null ? Interest.Other : picks.Judge(work.Where))
            {
                case Interest.Mine:
                    return Interest.Mine;
                case Interest.Unknown:
                    result = Interest.Unknown;
                    break;
            }
        }

        return result;
    }
}

/// <summary>How many titles of one kind a source has, next to the others.</summary>
/// <param name="Missing">Titles that another source surely has and this one does not.</param>
public readonly record struct TitleTotals(int Has, int OnlyHere, int Missing, int Unsure);

/// <param name="Sides">In the order of the columns.</param>
/// <param name="Rows">Holds only the kinds at least two sources know. A missing section must never look like missing titles.</param>
/// <param name="Decisions">The person's answers about any two of these sources.</param>
public sealed record Comparison(IReadOnlyList<ComparisonSide> Sides, IReadOnlyList<ComparedRow> Rows, IReadOnlyList<RowDecision> Decisions, DateTimeOffset? GuidesFrom)
{
    private (PickSet Picks, Interest Interest)? _scope;

    /// <summary>The same comparison with only some of its rows. Nothing is matched again, so picks never change what matches.</summary>
    public Comparison Only(PickSet picks, Interest interest)
    {
        ArgumentNullException.ThrowIfNull(picks);
        return this with { Rows = Rows.Where(row => row.Judge(picks) == interest).ToList(), _scope = (picks, interest) };
    }

    /// <summary>The titles of one source, also of kinds that no other source knows. Those are in no row.</summary>
    public IEnumerable<Work> Works(int side)
    {
        var all = Sides[side].Works.Works;
        return _scope is not { } scope ? all
            : Rows.Select(row => row.Row.Cells[side]).OfType<Work>().Concat(all.Where(work => !(Knows(work.Kind) && Sides[side].Knows(work.Kind)) && scope.Picks.Judge(work.Where) == scope.Interest));
    }

    /// <summary>A kind can be compared when at least two sources know it.</summary>
    public bool Knows(WorkKind kind) => Sides.Count(side => side.Knows(kind)) >= 2;

    /// <summary>True for a source that could have the title but does not.</summary>
    public bool IsMissing(ComparedRow row, int side)
    {
        ArgumentNullException.ThrowIfNull(row);
        return !row.Row.Unsure && row.Row.Cells[side] is null && Sides[side].Knows(row.Row.Kind);
    }

    /// <summary>Null when this kind is not known from this source, or there is nothing to compare it with.</summary>
    public TitleTotals? Totals(int side, WorkKind kind)
    {
        if (!Knows(kind) || !Sides[side].Knows(kind))
        {
            return null;
        }

        int has = 0, only = 0, missing = 0, unsure = 0;
        foreach (var row in Rows)
        {
            if (row.Row.Cells[side] is { } work)
            {
                if (work.Kind == kind)
                {
                    has++;
                    unsure += row.Row.Unsure ? 1 : 0;
                    only += !row.Row.Unsure && row.Present == 1 ? 1 : 0;
                }
            }
            else if (row.Row.Kind == kind && IsMissing(row, side))
            {
                missing++;
            }
        }

        return new TitleTotals(has, only, missing, unsure);
    }

    /// <summary>The same numbers as <see cref="Totals"/>, ready to be opened.</summary>
    public CountNode Open(int side, WorkKind kind)
    {
        var only = new HashSet<string>(StringComparer.Ordinal);
        var unsure = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in Rows)
        {
            if (row.Row.Cells[side] is { } work && (row.Row.Unsure || row.Present == 1))
            {
                (row.Row.Unsure ? unsure : only).Add(work.Key);
            }
        }

        var catalog = Sides[side].Catalog;
        var node = CountTree.Compared(catalog, kind, Sides[side].Source.Name, only, unsure);
        if (_scope is null)
        {
            return node;
        }

        var kept = Rows.Select(row => row.Row.Cells[side]?.Key).OfType<string>().ToHashSet(StringComparer.Ordinal);
        return Narrow(node);

        CountNode Narrow(CountNode whole)
        {
            var entries = whole.Entries.Where(position => catalog.List.Entries[position].WorkKey is { } key && kept.Contains(key)).ToList();
            return whole with { Count = entries.Count, Entries = entries, Parts = whole.Parts.Select(Narrow).ToList() };
        }
    }
}

/// <summary>Compares the current catalogs of two to four sources.</summary>
public sealed class ComparisonService(CompareQueries queries, GuideQueries guides)
{
    public async Task<Comparison> CompareAsync(IReadOnlyList<SourceSummary> sources, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sources);
        if (sources.Count is < TitleRows.MinSources or > TitleRows.MaxSources || sources.DistinctBy(static source => source.Id).Count() != sources.Count)
        {
            throw new ArgumentException($"Choose {TitleRows.MinSources} to {TitleRows.MaxSources} different sources.", nameof(sources));
        }

        var sides = new List<ComparisonSide>();
        foreach (var source in sources)
        {
            sides.Add(await LoadAsync(source, progress, cancellationToken));
        }

        progress?.Report("Matching");
        return await MatchAsync(sides, cancellationToken);
    }

    /// <summary>Stores an answer about two works (null forgets it) and matches again. Sources are given by position.</summary>
    public async Task<Comparison> DecideAsync(Comparison comparison, int first, string firstKey, int second, string secondKey, bool? confirmed, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(comparison);
        var (a, b) = (comparison.Sides[first], comparison.Sides[second]);
        var stored = await GetAnswersAsync(a, b, cancellationToken);
        await queries.SetDecisionAsync(a.Source.Id, b.Source.Id, firstKey, secondKey, confirmed, cancellationToken);

        // The answer before this one may be stored under the keys these channels had then.
        foreach (var (was, now) in stored)
        {
            if (was != now && now.KeyA == firstKey && now.KeyB == secondKey)
            {
                await queries.SetDecisionAsync(a.Source.Id, b.Source.Id, was.KeyA, was.KeyB, null, cancellationToken);
            }
        }

        return await MatchAsync(comparison.Sides, cancellationToken);
    }

    /// <summary>Forgets every answer about any two of these sources.</summary>
    public async Task<Comparison> ClearDecisionsAsync(Comparison comparison, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(comparison);
        foreach (var (a, b) in Pairs(comparison.Sides))
        {
            await queries.ClearDecisionsAsync(a.Source.Id, b.Source.Id, cancellationToken);
        }

        return await MatchAsync(comparison.Sides, cancellationToken);
    }

    private async Task<Comparison> MatchAsync(IReadOnlyList<ComparisonSide> sides, CancellationToken cancellationToken)
    {
        var decisions = new List<RowDecision>();
        foreach (var (a, b) in Pairs(sides))
        {
            decisions.AddRange((await GetAnswersAsync(a, b, cancellationToken)).Select(answer => new RowDecision(a.Source.Id, b.Source.Id, answer.Now.KeyA, answer.Now.KeyB, answer.Now.Confirmed)));
        }

        bool Known(Work work) => sides.Count(side => side.Knows(work.Kind)) >= 2;
        var rows = TitleRows.Build(
            sides.Select(side => new RowSource(side.Source.Id, side.Works.Works.Where(work => side.Knows(work.Kind) && Known(work)).ToList())).ToList(),
            decisions);
        var compared = GuideComparer.Compare(sides.Select(static side => new GuideSide(side.Works, side.Guide)).ToList(), rows);

        // Sorted once here, off the window's thread; the screen only filters.
        return new Comparison(
            sides,
            rows.Select((row, i) => new ComparedRow(row, compared?.Rows[i])).OrderBy(static row => row.Row.Kind).ThenBy(static row => row.Name, StringComparer.OrdinalIgnoreCase).ToList(),
            decisions,
            compared?.AtUtc);
    }

    /// <summary>The answers about two sources as they are stored, and with the keys their channels have today.</summary>
    private async Task<IReadOnlyList<(MatchDecision Stored, MatchDecision Now)>> GetAnswersAsync(ComparisonSide a, ComparisonSide b, CancellationToken cancellationToken)
    {
        var stored = (await queries.GetDecisionsAsync(a.Source.Id, b.Source.Id, cancellationToken))
            .Select(static answer => new MatchDecision(answer.KeyA, answer.KeyB, answer.Confirmed)).ToList();
        return stored.Zip(SavedAnswers.Translate(a.Works.Works, b.Works.Works, stored)).ToList();
    }

    private static IEnumerable<(ComparisonSide A, ComparisonSide B)> Pairs(IReadOnlyList<ComparisonSide> sides) =>
        sides.SelectMany((side, i) => sides.Skip(i + 1).Select(other => (side, other)));

    private async Task<ComparisonSide> LoadAsync(SourceSummary source, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        var snapshotId = source.CurrentSnapshotId ?? throw new ArgumentException("This source has no catalog yet.", nameof(source));
        progress?.Report($"Reading {source.Name}");
        var catalog = await CountService.LoadAsync(queries, snapshotId, cancellationToken);
        var stored = await guides.GetGuideAsync(snapshotId, cancellationToken);
        var guide = stored is null ? null : new SourceGuide(
            new DateTimeOffset(stored.Facts.ReadUtc, TimeSpan.Zero),
            stored.Facts.FingerprintVersion,
            stored.Channels,
            stored.Links.ToDictionary(static link => link.Key, static link => new GuideCopyLink(link.Value.ChannelRow, link.Value.Rule, link.Value.Approximate)));
        return new ComparisonSide(source, catalog, await queries.GetImportedSectionsAsync(snapshotId, cancellationToken), guide);
    }
}
