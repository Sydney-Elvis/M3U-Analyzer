using System.Diagnostics;
using M3UAnalyzer.Application.Guides;
using M3UAnalyzer.Data;
using M3UAnalyzer.Data.Catalog;
using M3UAnalyzer.Domain.Sources;
using M3UAnalyzer.Ingestion.Fetching;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace M3UAnalyzer.Trial;

/// <summary>Measures the guide of every source against the catalog that was imported before.</summary>
internal static class GuideTrial
{
    public static async Task<int> RunAsync(IServiceProvider services, IReadOnlyList<SourceConnection> connections)
    {
        var failed = 0;
        foreach (var connection in connections)
        {
            string? snapshotId;
            await using (var db = await services.GetRequiredService<IDbContextFactory<AnalyzerDbContext>>().CreateDbContextAsync())
            {
                snapshotId = await db.Sources.Where(source => source.Name == connection.Name).Select(source => source.CurrentSnapshotId).SingleOrDefaultAsync();
            }

            if (snapshotId is null)
            {
                Console.WriteLine($"{connection.Name}: no catalog yet. Run the tool without --guide first.");
                failed++;
                continue;
            }

            GC.Collect();
            var before = Environment.WorkingSet;
            var peak = before;
            using var sampler = new Timer(_ => peak = Math.Max(peak, Environment.WorkingSet), null, 0, 20);
            var timer = Stopwatch.StartNew();
            GuideDownload? download;
            try
            {
                download = await services.GetRequiredService<GuideReader>().ReadAsync(connection, CancellationToken.None);
            }
            catch (FetchFailedException exception)
            {
                Console.WriteLine($"{connection.Name}: {exception.Message}");
                failed++;
                continue;
            }
            catch (Exception exception)
            {
                Console.WriteLine($"{connection.Name}: unexpected error ({exception.GetType().Name}).");
                failed++;
                continue;
            }

            if (download is null)
            {
                Console.WriteLine($"{connection.Name}: no guide. Set EPG_URL or EPG_FILE in the .env file.");
                continue;
            }

            var items = await services.GetRequiredService<GuideQueries>().GetCandidatesAsync(snapshotId, CancellationToken.None);
            var figures = GuideFigures.Build(download.Guide, items);

            Console.Write(figures.ToText(connection.Name, download.Bytes, timer.Elapsed));
            Console.WriteLine($"  memory: {before / 1048576} MB before, {peak / 1048576} MB peak");
        }

        return failed == 0 ? 0 : 2;
    }
}
