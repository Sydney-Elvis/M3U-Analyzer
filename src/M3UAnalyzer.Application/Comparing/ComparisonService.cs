using M3UAnalyzer.Analysis.Matching;
using M3UAnalyzer.Data.Catalog;
using M3UAnalyzer.Domain.Imports;
using M3UAnalyzer.Domain.Sources;

namespace M3UAnalyzer.Application.Comparing;

/// <param name="Imported">The sections this source really has. What it holds in any other section is unknown.</param>
public sealed record ComparisonSide(SourceSummary Source, WorkList Works, IReadOnlySet<CatalogSection> Imported)
{
    public bool Knows(WorkKind kind) => Imported.Contains(kind switch
    {
        WorkKind.Movie => CatalogSection.Vod,
        WorkKind.Series => CatalogSection.Series,
        _ => CatalogSection.Live,
    });
}

/// <param name="Matches">Holds only the kinds both sources know. A missing section must never look like missing titles.</param>
public sealed record Comparison(ComparisonSide A, ComparisonSide B, IReadOnlyList<MatchResult> Matches)
{
    public bool Knows(WorkKind kind) => A.Knows(kind) && B.Knows(kind);
}

/// <summary>Compares the current catalogs of two sources.</summary>
public sealed class ComparisonService(CompareQueries queries)
{
    public async Task<Comparison> CompareAsync(SourceSummary a, SourceSummary b, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        if (a.Id == b.Id)
        {
            throw new ArgumentException("Choose two different sources.", nameof(b));
        }

        var sideA = await LoadAsync(a, progress, cancellationToken);
        var sideB = await LoadAsync(b, progress, cancellationToken);
        progress?.Report("Matching");
        return await MatchAsync(sideA, sideB, cancellationToken);
    }

    /// <summary>Stores an answer (null forgets it) and matches again.</summary>
    public async Task<Comparison> DecideAsync(Comparison comparison, string keyA, string keyB, bool? confirmed, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(comparison);
        await queries.SetDecisionAsync(comparison.A.Source.Id, comparison.B.Source.Id, keyA, keyB, confirmed, cancellationToken);
        return await MatchAsync(comparison.A, comparison.B, cancellationToken);
    }

    public async Task<Comparison> ClearDecisionsAsync(Comparison comparison, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(comparison);
        await queries.ClearDecisionsAsync(comparison.A.Source.Id, comparison.B.Source.Id, cancellationToken);
        return await MatchAsync(comparison.A, comparison.B, cancellationToken);
    }

    private async Task<Comparison> MatchAsync(ComparisonSide a, ComparisonSide b, CancellationToken cancellationToken)
    {
        var decisions = await queries.GetDecisionsAsync(a.Source.Id, b.Source.Id, cancellationToken);
        var matches = Matcher.Run(Known(a.Works.Works), Known(b.Works.Works), decisions.Select(static d => new MatchDecision(d.KeyA, d.KeyB, d.Confirmed)).ToList());
        // Sorted once here, off the window's thread; the screen only filters.
        return new Comparison(a, b, matches.OrderBy(static m => m.Kind).ThenBy(static m => (m.A ?? m.B)!.Name, StringComparer.OrdinalIgnoreCase).ToList());

        List<Work> Known(IReadOnlyList<Work> works) => works.Where(work => a.Knows(work.Kind) && b.Knows(work.Kind)).ToList();
    }

    private async Task<ComparisonSide> LoadAsync(SourceSummary source, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        var snapshotId = source.CurrentSnapshotId ?? throw new ArgumentException("This source has no catalog yet.", nameof(source));
        progress?.Report($"Reading {source.Name}");
        var items = await queries.GetItemsAsync(snapshotId, cancellationToken);
        var works = WorkBuilder.Build(items.Select(static item => new MatchInput(item.ItemId, item.ContentType, item.Title, item.Group, item.TmdbId)).ToList());
        return new ComparisonSide(source, works, await queries.GetImportedSectionsAsync(snapshotId, cancellationToken));
    }
}
