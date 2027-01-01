// Developer tool, not shipped: imports every source in the .env file and prints counts. Never prints logins, addresses or titles.
using System.Diagnostics;
using M3UAnalyzer.Application;
using M3UAnalyzer.Application.Connections;
using M3UAnalyzer.Application.Imports;
using M3UAnalyzer.Data;
using M3UAnalyzer.Data.Sources;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

var paths = args.Length == 1 ? new AppPaths(args[0]) : AppPaths.ForCurrentUser();
#if DEBUG
if (args.Length == 0)
{
    paths = paths.PreferProjectEnvFile(AppContext.BaseDirectory);
}
#endif
await using var services = new ServiceCollection().AddAnalyzer(paths).BuildServiceProvider();
await services.StartAnalyzerAsync(CancellationToken.None);

Console.WriteLine($"Data folder: {paths.DataDirectory}");
Console.WriteLine($".env file: {paths.EnvFile}");
var env = EnvConnectionReader.Load(paths.EnvDirectory);
foreach (var problem in env.Problems)
{
    Console.WriteLine($"Problem: {problem}");
}

if (env.Connections.Count == 0)
{
    Console.WriteLine("No sources found in the .env file.");
    return 1;
}

var failed = 0;
foreach (var connection in env.Connections)
{
    var id = await services.GetRequiredService<SourceRepository>().SaveAsync(connection, CancellationToken.None);
    var timer = Stopwatch.StartNew();
    var result = await services.GetRequiredService<ImportService>().ImportAsync(id, connection, null, CancellationToken.None);
    Console.WriteLine($"{connection.Name}: {result.Status} in {timer.Elapsed.TotalSeconds:0.0} s {result.Error}");
    failed += result.Error is null ? 0 : 1;

    await using var db = await services.GetRequiredService<IDbContextFactory<AnalyzerDbContext>>().CreateDbContextAsync();
    var snapshot = await db.Snapshots.SingleAsync(item => item.Id == result.SnapshotId);
    Console.WriteLine($"  account: status {snapshot.AccountStatus ?? "unknown"}, connections {snapshot.AccountMaxConnections?.ToString() ?? "unknown"}, expires {snapshot.AccountExpiresUtc?.ToString("yyyy-MM-dd") ?? "unknown"}");
    foreach (var section in await db.SnapshotSections.Where(item => item.SnapshotId == snapshot.Id).ToListAsync())
    {
        Console.WriteLine($"  {section.Section}: {section.Status}, {section.ItemCount}");
    }

    foreach (var warning in await db.ImportWarnings.Where(item => item.SnapshotId == snapshot.Id).ToListAsync())
    {
        Console.WriteLine($"  warning {warning.Section} {warning.Code}: {warning.Count}");
    }
}

using var process = Process.GetCurrentProcess();
Console.WriteLine($"Peak memory: {process.PeakWorkingSet64 / 1024 / 1024} MB");
return failed == 0 ? 0 : 2;
