using M3UAnalyzer.Application.Imports;
using M3UAnalyzer.Data;
using M3UAnalyzer.Data.Sources;
using M3UAnalyzer.Domain.Sources;
using M3UAnalyzer.Ingestion.Fetching;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace M3UAnalyzer.Application.Tests.TestSupport;

/// <summary>The real app without a window: real wiring and database in a temp folder, with <see cref="FakeProvider"/> as the internet.</summary>
public sealed class TestApp : IAsyncDisposable
{
    private readonly ServiceProvider _services;

    private TestApp(AppPaths paths)
    {
        Paths = paths;
        Provider = new FakeProvider(paths.TempDirectory);
        _services = new ServiceCollection().AddAnalyzer(paths).AddSingleton<ISourceFetcher>(Provider).BuildServiceProvider(validateScopes: true);
    }

    public AppPaths Paths { get; }

    public FakeProvider Provider { get; }

    public IServiceProvider Services => _services;

    public ImportService Imports => _services.GetRequiredService<ImportService>();

    public static async Task<TestApp> StartAsync()
    {
        var app = new TestApp(new AppPaths(Path.Combine(Path.GetTempPath(), $"m3ua-app-{Guid.NewGuid():N}")));
        await app._services.StartAnalyzerAsync(CancellationToken.None);
        return app;
    }

    public AnalyzerDbContext OpenDatabase() => _services.GetRequiredService<IDbContextFactory<AnalyzerDbContext>>().CreateDbContext();

    public Task<string> SaveAsync(SourceConnection connection) => _services.GetRequiredService<SourceRepository>().SaveAsync(connection, CancellationToken.None);

    public async Task<ImportResult> ImportAsync(SourceConnection connection, CancellationToken cancellationToken = default) =>
        await Imports.ImportAsync(await SaveAsync(connection), connection, null, cancellationToken);

    /// <summary>Every text value in every table, as "table.column: value".</summary>
    public async Task<List<string>> AllStoredTextAsync()
    {
        await using var connection = new SqliteConnection(AnalyzerDatabase.CreateConnectionString(Paths.DatabaseFile));
        await connection.OpenAsync();
        var result = new List<string>();
        foreach (var column in await ReadAsync(connection, "SELECT m.name || '.' || c.name FROM sqlite_master m JOIN pragma_table_info(m.name) c WHERE m.type = 'table';"))
        {
            var parts = column.Split('.');
            result.AddRange((await ReadAsync(connection, $"SELECT CAST(\"{parts[1]}\" AS TEXT) FROM \"{parts[0]}\" WHERE \"{parts[1]}\" IS NOT NULL;")).Select(value => $"{column}: {value}"));
        }

        return result;
    }

    public async ValueTask DisposeAsync()
    {
        await _services.DisposeAsync();
        SqliteConnection.ClearAllPools();
        Directory.Delete(Paths.DataDirectory, recursive: true);
    }

    private static async Task<List<string>> ReadAsync(SqliteConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await using var reader = await command.ExecuteReaderAsync();
        var values = new List<string>();
        while (await reader.ReadAsync())
        {
            values.Add(reader.GetString(0));
        }

        return values;
    }
}
