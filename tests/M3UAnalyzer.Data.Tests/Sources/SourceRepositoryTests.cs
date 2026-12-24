using M3UAnalyzer.Data.Snapshots;
using M3UAnalyzer.Data.Sources;
using M3UAnalyzer.Data.Tests.TestSupport;
using M3UAnalyzer.Domain.Catalog;
using M3UAnalyzer.Domain.Imports;
using M3UAnalyzer.Domain.Sources;
using Microsoft.EntityFrameworkCore;

namespace M3UAnalyzer.Data.Tests.Sources;

[TestClass]
public sealed class SourceRepositoryTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 23, 10, 0, 0, TimeSpan.Zero);

    private static SourceRepository Create(TempDatabase database) => new(new TestContextFactory(database), new FixedTimeProvider(T0));

    [TestMethod]
    public async Task Save_StoresNoSecret()
    {
        await using var database = await TempDatabase.CreateAsync();
        var repository = Create(database);

        await repository.SaveAsync(SourceConnection.ForXtream("A", "http://example.invalid:8080", "alice", "s3cret"), CancellationToken.None);
        await repository.SaveAsync(SourceConnection.ForPlaylistUrl("B", "http://example.invalid/playlist/alice/s3cret"), CancellationToken.None);

        var stored = string.Join("\n", await database.ColumnAsync("SELECT Name || '|' || Kind || '|' || DisplayLocation FROM Sources ORDER BY Name;"));
        Assert.AreEqual("A|Xtream|http://example.invalid:8080\nB|M3uUrl|http://example.invalid", stored);
        var columns = await database.ColumnAsync("SELECT name FROM pragma_table_info('Sources');");
        Assert.IsFalse(columns.Contains("ProtectedSecret"));
    }

    [TestMethod]
    public async Task Save_SameNameWithNewAddress_KeepsTheSource()
    {
        await using var database = await TempDatabase.CreateAsync();
        var repository = Create(database);
        var id = await repository.SaveAsync(SourceConnection.ForXtream("Provider A", "http://old.example.invalid", "alice", "s3cret"), CancellationToken.None);

        var again = await repository.SaveAsync(SourceConnection.ForPlaylistUrl("PROVIDER a", "http://new.example.invalid/x"), CancellationToken.None);

        Assert.AreEqual(id, again);
        var source = (await repository.ListAsync(CancellationToken.None)).Single();
        Assert.AreEqual("Provider A", source.Name);
        Assert.AreEqual("http://new.example.invalid", source.DisplayLocation);
        Assert.AreEqual(SourceKind.M3uUrl, source.Kind);
    }

    [TestMethod]
    public async Task Delete_RemovesOnlyThatSourceAndItsCatalog()
    {
        await using var database = await TempDatabase.CreateAsync();
        var repository = Create(database);
        var ids = new List<string>();
        foreach (var name in new[] { "A", "B" })
        {
            var sourceId = await repository.SaveAsync(SourceConnection.ForPlaylistUrl(name, "http://example.invalid"), CancellationToken.None);
            var snapshotId = await Seed.SnapshotAsync(database, sourceId);
            await new SnapshotWriter(database.ConnectionString, snapshotId).AddItemsAsync(
                [new RawCatalogItem { Ordinal = 0, ContentType = ContentType.Live, ContentTypeBasis = ContentTypeBasis.UrlInferred, RawTitle = name, DisplayTitle = name, GroupNames = ["G"] }],
                CancellationToken.None);
            ids.Add(sourceId);
        }

        Assert.IsTrue(await repository.DeleteAsync(ids[0], CancellationToken.None));
        Assert.IsFalse(await repository.DeleteAsync(ids[0], CancellationToken.None));

        await using var db = database.CreateContext();
        Assert.AreEqual("B", (await db.Sources.SingleAsync()).Name);
        Assert.AreEqual(1, await db.Snapshots.CountAsync());
        Assert.AreEqual("B", (await db.Items.SingleAsync()).RawTitle);
    }

    [TestMethod]
    public async Task Finish_StoresAccountFacts_Redacted()
    {
        await using var database = await TempDatabase.CreateAsync();
        var snapshots = new SnapshotService(new TestContextFactory(database), new FixedTimeProvider(T0));
        var sourceId = await Seed.SourceAsync(database);
        var expires = new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        var first = await snapshots.BeginAsync(sourceId, null, 1, CancellationToken.None);
        await snapshots.FinishAsync(first, new SnapshotFinish(Account: new SnapshotAccount("Active", expires, 2)), CancellationToken.None);
        var second = await snapshots.BeginAsync(sourceId, null, 1, CancellationToken.None);
        await snapshots.FinishAsync(second, new SnapshotFinish(Account: new SnapshotAccount("see http://example.invalid/get.php?password=s3cret " + new string('x', 100), null, null)), CancellationToken.None);

        await using var db = database.CreateContext();
        var stored = await db.Snapshots.SingleAsync(snapshot => snapshot.Id == first);
        Assert.AreEqual("Active", stored.AccountStatus);
        Assert.AreEqual(expires, stored.AccountExpiresUtc);
        Assert.AreEqual(2, stored.AccountMaxConnections);
        var untrusted = (await db.Snapshots.SingleAsync(snapshot => snapshot.Id == second)).AccountStatus!;
        Assert.AreEqual(64, untrusted.Length);
        Assert.IsFalse(untrusted.Contains("s3cret", StringComparison.Ordinal));
    }
}
