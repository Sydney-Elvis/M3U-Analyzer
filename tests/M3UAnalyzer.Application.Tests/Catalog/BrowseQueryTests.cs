using M3UAnalyzer.Application.Catalog;
using M3UAnalyzer.Application.Tests.TestSupport;
using M3UAnalyzer.Data.Catalog;
using M3UAnalyzer.Data.Sources;
using M3UAnalyzer.Domain.Catalog;
using M3UAnalyzer.Domain.Sources;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace M3UAnalyzer.Application.Tests.Catalog;

[TestClass]
public sealed class BrowseQueryTests
{
    private static readonly SourceConnection Playlist = SourceConnection.ForPlaylistUrl("Playlist", "http://example.invalid/list.m3u");

    private static async Task<(TestApp App, string SnapshotId, CatalogQueries Queries)> ImportedAsync()
    {
        var app = await TestApp.StartAsync();
        var result = await app.ImportAsync(Playlist);
        return (app, result.SnapshotId, app.Services.GetRequiredService<CatalogQueries>());
    }

    private static async Task<long> ScalarAsync(TestApp app, string sql)
    {
        await using var connection = new SqliteConnection($"Data Source={app.Paths.DatabaseFile}");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return (long)(await command.ExecuteScalarAsync())!;
    }

    [TestMethod]
    public async Task Query_FiltersAndPages()
    {
        var (app, snapshot, queries) = await ImportedAsync();
        await using var _ = app;

        var all = await queries.QueryAsync(new CatalogQuery(snapshot), CancellationToken.None);
        Assert.AreEqual(20, all.TotalCount);
        var expected = all.Items
            .OrderBy(static i => i.ContentType).ThenBy(static i => i.Ordinal)
            .Select(static i => i.Ordinal).ToArray();
        CollectionAssert.AreEqual(expected, all.Items.Select(static i => i.Ordinal).ToArray(), "live, then movies, then series, each in the provider's order");

        var movies = await queries.QueryAsync(new CatalogQuery(snapshot, ContentType.Vod), CancellationToken.None);
        Assert.AreEqual(3, movies.TotalCount);

        var cnn = await queries.QueryAsync(new CatalogQuery(snapshot, Text: "cnn"), CancellationToken.None);
        CollectionAssert.AreEqual(new[] { 0, 2 }, cnn.Items.Select(static i => i.Ordinal).ToArray());

        var third = await queries.QueryAsync(new CatalogQuery(snapshot, Page: 3, PageSize: 7), CancellationToken.None);
        Assert.AreEqual((6, 20), (third.Items.Count, third.TotalCount));

        var clamped = await queries.QueryAsync(new CatalogQuery(snapshot, Page: 0, PageSize: 1000), CancellationToken.None);
        Assert.AreEqual((1, 200), (clamped.Page, clamped.PageSize));

        var injection = await queries.QueryAsync(new CatalogQuery(snapshot, Text: "') OR 1=1 --"), CancellationToken.None);
        Assert.AreEqual(0, injection.TotalCount);
    }

    [TestMethod]
    public async Task Query_ShowsOrHidesSelectedGroups()
    {
        var (app, snapshot, queries) = await ImportedAsync();
        await using var _ = app;
        var groups = await queries.GetGroupsAsync(snapshot, null, CancellationToken.None);
        var chosen = groups.Where(static g => g.ItemCount > 0).Take(2).ToList();
        var ids = chosen.Select(static g => g.GroupId).ToList();

        var shown = await queries.QueryAsync(new CatalogQuery(snapshot, GroupIds: ids), CancellationToken.None);
        var hidden = await queries.QueryAsync(new CatalogQuery(snapshot, GroupIds: ids, ExcludeGroups: true), CancellationToken.None);

        Assert.IsTrue(shown.TotalCount > 0);
        Assert.AreEqual(20, shown.TotalCount + hidden.TotalCount);
    }

    [TestMethod]
    public async Task Detail_HasSourceFactsAndNoAddress()
    {
        var (app, snapshot, queries) = await ImportedAsync();
        await using var _ = app;
        var first = (await queries.QueryAsync(new CatalogQuery(snapshot, PageSize: 1), CancellationToken.None)).Items[0];

        var item = await queries.GetItemAsync(first.ItemId, CancellationToken.None);

        Assert.IsNotNull(item);
        Assert.AreEqual(("cnn", "US", VideoQuality.HD), (item.BaseKey, item.Prefix, item.Quality));
        Assert.IsFalse(typeof(ItemDetail).GetProperties().Any(static p => p.Name.Contains("Stream", StringComparison.Ordinal)));
        Assert.IsNull(await queries.GetItemAsync(-1, CancellationToken.None));
    }

    [TestMethod]
    public async Task Index_IsRebuiltWhenMissing_AndRemovedWithTheSource()
    {
        var (app, snapshot, queries) = await ImportedAsync();
        await using var _ = app;
        await ScalarAsync(app, "DELETE FROM ItemSearch; DELETE FROM ItemDerived; SELECT 0;");

        await app.Services.GetRequiredService<CatalogIndexer>().EnsureAsync(snapshot, null, CancellationToken.None);

        Assert.AreEqual(2, (await queries.QueryAsync(new CatalogQuery(snapshot, Text: "cnn"), CancellationToken.None)).TotalCount);

        var sources = app.Services.GetRequiredService<SourceRepository>();
        await sources.DeleteAsync((await sources.ListAsync(CancellationToken.None))[0].Id, CancellationToken.None);
        Assert.AreEqual(0, await ScalarAsync(app, "SELECT (SELECT COUNT(*) FROM ItemSearch) + (SELECT COUNT(*) FROM ItemDerived);"));
    }

    [TestMethod]
    public async Task Report_CountsTheFixture()
    {
        var (app, snapshot, _) = await ImportedAsync();
        await using var __ = app;

        var report = await app.Services.GetRequiredService<ReportService>().BuildAsync(snapshot, null, CancellationToken.None);

        Assert.IsNotNull(report);
        Assert.AreEqual("14", report.Overview.Sections[0].Value.Text);
        var findings = report.Findings.ToDictionary(static f => f.RuleId, static f => f.Count);
        Assert.AreEqual((1, 2, 2, 2, 1), (findings["Q004"], findings["Q005"], findings["Q006"], findings["Q007"], findings["Q009"]));
    }
}
