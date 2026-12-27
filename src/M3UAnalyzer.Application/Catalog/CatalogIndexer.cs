using M3UAnalyzer.Analysis.Naming;
using M3UAnalyzer.Data;
using M3UAnalyzer.Data.Catalog;

namespace M3UAnalyzer.Application.Catalog;

/// <summary>Reads the names of one snapshot and makes it searchable. Safe to call again: it does nothing when done.</summary>
public sealed class CatalogIndexer(AppPaths paths)
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task EnsureAsync(string snapshotId, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var writer = new CatalogIndexWriter(AnalyzerDatabase.CreateConnectionString(paths.DatabaseFile));
            if (!await writer.NeedsIndexAsync(snapshotId, NameAnalyzer.RulesVersion, cancellationToken))
            {
                return;
            }

            progress?.Report("Preparing search");
            await writer.IndexAsync(snapshotId, NameAnalyzer.Analyze, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }
}
