using M3UAnalyzer.Application.Tests.TestSupport;
using M3UAnalyzer.Domain.Imports;
using M3UAnalyzer.Domain.Sources;
using Microsoft.EntityFrameworkCore;

namespace M3UAnalyzer.Application.Tests.Imports;

[TestClass]
public sealed class EmptyImportTests
{
    private const string PlaylistFixture = "m3u/defects-small.m3u";
    private const string EmptyMessage = "The source returned no channels, movies or series.";

    private static readonly SourceConnection Playlist = SourceConnection.ForPlaylistUrl("Playlist", "http://example.invalid/list.m3u");
    private static readonly SourceConnection Panel = SourceConnection.ForXtream("Panel", "http://example.invalid:8080", "alice", "s3cret");

    [TestMethod]
    [DataRow("")]
    [DataRow("#EXTM3U\n")]
    [DataRow("<html><body>Account expired</body></html>")]
    public async Task EmptyPlaylist_Fails(string body)
    {
        await using var app = await TestApp.StartAsync();
        app.Provider.Overrides[PlaylistFixture] = body;

        var result = await app.ImportAsync(Playlist);

        Assert.AreEqual(SnapshotStatus.Failed, result.Status);
        Assert.AreEqual(EmptyMessage, result.Error);
        await using var db = app.OpenDatabase();
        Assert.IsNull((await db.Sources.SingleAsync()).CurrentSnapshotId);
    }

    [TestMethod]
    public async Task RepeatedEmptyImports_KeepTheLastGoodCatalog()
    {
        await using var app = await TestApp.StartAsync();
        var good = await app.ImportAsync(Playlist);
        app.Provider.Overrides[PlaylistFixture] = "#EXTM3U\n";

        for (var i = 0; i < 5; i++)
        {
            await app.ImportAsync(Playlist);
        }

        await using var db = app.OpenDatabase();
        Assert.AreEqual(good.SnapshotId, (await db.Sources.SingleAsync()).CurrentSnapshotId);
        Assert.AreEqual(20, await db.Items.CountAsync(item => item.SnapshotId == good.SnapshotId));
    }

    [TestMethod]
    public async Task EmptyXtreamCatalog_Fails_AndKeepsTheAccountFacts()
    {
        await using var app = await TestApp.StartAsync();
        app.Provider.Overrides["xtream/live_streams.json"] = "[]";
        app.Provider.Overrides["xtream/vod_streams.json"] = "[]";
        app.Provider.Overrides["xtream/series.json"] = "[]";

        var result = await app.ImportAsync(Panel);

        Assert.AreEqual(SnapshotStatus.Failed, result.Status);
        Assert.AreEqual(EmptyMessage, result.Error);
        await using var db = app.OpenDatabase();
        Assert.AreEqual("Active", (await db.Snapshots.SingleAsync()).AccountStatus);
    }

    [TestMethod]
    public async Task OneEmptyXtreamSection_IsStillImported()
    {
        await using var app = await TestApp.StartAsync();
        app.Provider.Overrides["xtream/vod_streams.json"] = "[]";

        var result = await app.ImportAsync(Panel);

        Assert.AreEqual(SnapshotStatus.Complete, result.Status, result.Error);
    }
}
