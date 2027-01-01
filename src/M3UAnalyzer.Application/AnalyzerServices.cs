using M3UAnalyzer.Application.Catalog;
using M3UAnalyzer.Application.Comparing;
using M3UAnalyzer.Application.Connections;
using M3UAnalyzer.Application.Counts;
using M3UAnalyzer.Application.Exports;
using M3UAnalyzer.Application.Guides;
using M3UAnalyzer.Application.Imports;
using M3UAnalyzer.Application.Interests;
using M3UAnalyzer.Application.ViewModels;
using M3UAnalyzer.Data;
using M3UAnalyzer.Data.Catalog;
using M3UAnalyzer.Data.Snapshots;
using M3UAnalyzer.Data.Sources;
using M3UAnalyzer.Ingestion.Fetching;
using M3UAnalyzer.Ingestion.M3u;
using M3UAnalyzer.Ingestion.Xtream;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace M3UAnalyzer.Application;

/// <summary>The one place that wires the app together. The desktop project calls both methods at startup.</summary>
public static class AnalyzerServices
{
    public static IServiceCollection AddAnalyzer(this IServiceCollection services, AppPaths paths)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(paths);
        services.AddSingleton(paths);
        services.AddSingleton(TimeProvider.System);
        services.AddDbContextFactory<AnalyzerDbContext>(options => options.UseSqlite(AnalyzerDatabase.CreateConnectionString(paths.DatabaseFile)));
        services.AddSingleton<SnapshotService>();
        services.AddSingleton<SourceRepository>();
        services.AddSingleton<SessionConnections>();
        services.AddSingleton<ISourceFetcher>(_ => new SourceFetcher(paths.TempDirectory, "M3UAnalyzer/0.1"));
        services.AddSingleton(XtreamRequestPolicy.Default);
        services.AddSingleton<IXtreamApiClient, XtreamApiClient>();
        services.AddSingleton<M3uImporter>();
        services.AddSingleton<XtreamImporter>();
        services.AddSingleton<ImportService>();
        services.AddSingleton<GuideReader>();
        services.AddSingleton<GuideImporter>();
        services.AddSingleton(_ => new GuideWriter(AnalyzerDatabase.CreateConnectionString(paths.DatabaseFile)));
        services.AddSingleton(_ => new GuideQueries(AnalyzerDatabase.CreateConnectionString(paths.DatabaseFile)));
        services.AddSingleton<CatalogIndexer>();
        services.AddSingleton(_ => new CatalogQueries(AnalyzerDatabase.CreateConnectionString(paths.DatabaseFile)));
        services.AddSingleton<SnapshotReportQueries>();
        services.AddSingleton(provider => new CompareQueries(provider.GetRequiredService<IDbContextFactory<AnalyzerDbContext>>(), AnalyzerDatabase.CreateConnectionString(paths.DatabaseFile)));
        services.AddSingleton<ComparisonService>();
        services.AddSingleton<CountService>();
        services.AddSingleton<CatalogExporter>();
        services.AddSingleton<CompareViewModel>();
        services.AddSingleton<ReportService>();
        services.AddSingleton<SourcesViewModel>();
        services.AddSingleton<BrowseViewModel>();
        services.AddSingleton<InterestStore>();
        services.AddSingleton<InterestsViewModel>();
        services.AddSingleton<OverviewViewModel>();
        return services;
    }

    /// <summary>Creates the folders, updates the database, and marks imports that a crash interrupted as failed.</summary>
    public static async Task StartAnalyzerAsync(this IServiceProvider services, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.GetRequiredService<AppPaths>().Prepare();
        await using (var db = await services.GetRequiredService<IDbContextFactory<AnalyzerDbContext>>().CreateDbContextAsync(cancellationToken))
        {
            await AnalyzerDatabase.InitializeAsync(db, cancellationToken);
        }

        await services.GetRequiredService<SnapshotService>().RecoverInterruptedAsync(cancellationToken);
    }
}
