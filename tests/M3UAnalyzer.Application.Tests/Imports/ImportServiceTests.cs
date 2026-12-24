using M3UAnalyzer.Application.Tests.TestSupport;
using M3UAnalyzer.Data.Entities;
using M3UAnalyzer.Domain.Catalog;
using M3UAnalyzer.Domain.Imports;
using M3UAnalyzer.Domain.Sources;
using M3UAnalyzer.Ingestion.Fetching;
using Microsoft.EntityFrameworkCore;

namespace M3UAnalyzer.Application.Tests.Imports;

[TestClass]
public sealed class ImportServiceTests
{
    private static readonly SourceConnection Playlist = SourceConnection.ForPlaylistUrl("Playlist", "http://example.invalid/get.php?username=alice&password=s3cret");
    private static readonly SourceConnection Panel = SourceConnection.ForXtream("Panel", "http://example.invalid:8080", "alice", "s3cret");

    private static async Task<Dictionary<ContentType, int>> CountAsync(TestApp app, string snapshotId)
    {
        await using var db = app.OpenDatabase();
        return await db.Items.Where(item => item.SnapshotId == snapshotId).GroupBy(item => item.ContentType).ToDictionaryAsync(static g => g.Key, static g => g.Count());
    }

    [TestMethod]
    public async Task PlaylistUrl_IsImported()
    {
        await using var app = await TestApp.StartAsync();

        var result = await app.ImportAsync(Playlist);

        Assert.AreEqual(SnapshotStatus.Complete, result.Status, result.Error);
        Assert.IsNull(result.Error);
        var counts = await CountAsync(app, result.SnapshotId);
        Assert.AreEqual((14, 3, 2, 1), (counts[ContentType.Live], counts[ContentType.Vod], counts[ContentType.Series], counts[ContentType.Unknown]));
        await using var db = app.OpenDatabase();
        Assert.AreEqual(result.SnapshotId, (await db.Sources.SingleAsync()).CurrentSnapshotId);
        Assert.AreEqual(40, (await db.Snapshots.SingleAsync()).CoreReference!.Length);
        Assert.AreEqual(0, Directory.GetFiles(app.Paths.TempDirectory).Length);
    }

    [TestMethod]
    public async Task PlaylistFile_GivesTheSameCatalog_WithoutTheNetwork()
    {
        await using var app = await TestApp.StartAsync();
        var file = Path.Combine(AppContext.BaseDirectory, "Fixtures", "m3u", "defects-small.m3u");

        var result = await app.ImportAsync(SourceConnection.ForPlaylistFile("File", file));

        Assert.AreEqual(SnapshotStatus.Complete, result.Status, result.Error);
        Assert.AreEqual(14, (await CountAsync(app, result.SnapshotId))[ContentType.Live]);
        Assert.AreEqual(0, app.Provider.Requests.Count);
    }

    [TestMethod]
    public async Task MissingFile_FailsClearly()
    {
        await using var app = await TestApp.StartAsync();

        var result = await app.ImportAsync(SourceConnection.ForPlaylistFile("File", Path.Combine(app.Paths.DataDirectory, "missing.m3u")));

        Assert.AreEqual(SnapshotStatus.Failed, result.Status);
        Assert.AreEqual("The playlist file was not found.", result.Error);
    }

    [TestMethod]
    public async Task Xtream_ImportsCatalogAndAccount()
    {
        await using var app = await TestApp.StartAsync();

        var result = await app.ImportAsync(Panel);

        Assert.AreEqual(SnapshotStatus.Complete, result.Status, result.Error);
        var counts = await CountAsync(app, result.SnapshotId);
        Assert.AreEqual((4, 2, 1), (counts[ContentType.Live], counts[ContentType.Vod], counts[ContentType.Series]));
        await using var db = app.OpenDatabase();
        var snapshot = await db.Snapshots.SingleAsync();
        Assert.AreEqual("Active", snapshot.AccountStatus);
        Assert.AreEqual(2, snapshot.AccountMaxConnections);
        Assert.AreEqual(new DateTime(2026, 1, 1, 0, 0, 0), snapshot.AccountExpiresUtc);
    }

    [TestMethod]
    public async Task RejectedLogin_FailsClearly()
    {
        await using var app = await TestApp.StartAsync();
        app.Provider.Overrides["xtream/account_info.json"] = """{"user_info":{"auth":0}}""";

        var result = await app.ImportAsync(Panel);

        Assert.AreEqual(SnapshotStatus.Failed, result.Status);
        Assert.AreEqual("The provider rejected the Xtream credentials.", result.Error);
    }

    [TestMethod]
    public async Task FailedImport_KeepsTheLastGoodSnapshot()
    {
        await using var app = await TestApp.StartAsync();
        var good = await app.ImportAsync(Playlist);
        app.Provider.Failure = new FetchFailedException(FetchFailureKind.HttpStatus, "HTTP 503 from http://example.invalid");

        var bad = await app.ImportAsync(Playlist);

        Assert.AreEqual(SnapshotStatus.Failed, bad.Status);
        Assert.AreEqual("HTTP 503 from http://example.invalid", bad.Error);
        await using var db = app.OpenDatabase();
        Assert.AreEqual(good.SnapshotId, (await db.Sources.SingleAsync()).CurrentSnapshotId);
        Assert.AreEqual(20, await db.Items.CountAsync());
    }

    [TestMethod]
    public async Task UnknownError_NeverShowsItsMessage()
    {
        await using var app = await TestApp.StartAsync();
        app.Provider.Failure = new InvalidOperationException("http://alice:s3cret@example.invalid");

        var result = await app.ImportAsync(Playlist);

        Assert.AreEqual("Unexpected error (InvalidOperationException).", result.Error);
    }

    [TestMethod]
    public async Task Cancel_IsRecorded()
    {
        await using var app = await TestApp.StartAsync();
        using var cancel = new CancellationTokenSource();
        app.Provider.BeforeAnswer = token =>
        {
            cancel.Cancel();
            return Task.FromCanceled(token);
        };

        var result = await app.ImportAsync(Playlist, cancel.Token);

        Assert.AreEqual(SnapshotStatus.Cancelled, result.Status);
        await using var db = app.OpenDatabase();
        Assert.AreEqual(SnapshotStatus.Cancelled, (await db.Snapshots.SingleAsync()).Status);
        Assert.IsNull((await db.Sources.SingleAsync()).CurrentSnapshotId);
    }

    [TestMethod]
    public async Task ImportsRunOneAtATime()
    {
        await using var app = await TestApp.StartAsync();
        var running = 0;
        var most = 0;
        app.Provider.BeforeAnswer = async token =>
        {
            most = Math.Max(most, Interlocked.Increment(ref running));
            await Task.Delay(50, token);
            Interlocked.Decrement(ref running);
        };

        await Task.WhenAll(app.ImportAsync(Playlist), app.ImportAsync(SourceConnection.ForPlaylistUrl("Other", "http://example.invalid/list.m3u")));

        Assert.AreEqual(1, most);
        Assert.AreEqual(2, app.Provider.Requests.Count);
    }

    [TestMethod]
    public async Task Policy_FollowsTheConnection()
    {
        await using var app = await TestApp.StartAsync();

        await app.ImportAsync(Playlist);
        await app.ImportAsync(SourceConnection.ForPlaylistUrl("Local", "http://example.invalid/list.m3u", allowPrivateNetwork: true));

        Assert.IsFalse(app.Provider.Requests[0].Policy.AllowPrivateNetworks);
        Assert.IsTrue(app.Provider.Requests[1].Policy.AllowPrivateNetworks);
        Assert.AreEqual(64L * 1024 * 1024, app.Provider.Requests[0].Policy.MaxBytes);
    }

    [TestMethod]
    public async Task OldSnapshots_AreRemoved()
    {
        await using var app = await TestApp.StartAsync();

        for (var i = 0; i < 5; i++)
        {
            await app.ImportAsync(Playlist);
        }

        await using var db = app.OpenDatabase();
        Assert.AreEqual(4, await db.Snapshots.CountAsync(), "the current one plus three older ones");
    }

    [TestMethod]
    public async Task InterruptedImport_IsFailedAtTheNextStart()
    {
        await using var app = await TestApp.StartAsync();
        var sourceId = await app.SaveAsync(Playlist);
        await using (var db = app.OpenDatabase())
        {
            db.Snapshots.Add(new SnapshotEntity { Id = "s1", SourceId = sourceId, Status = SnapshotStatus.Importing, StartedUtc = DateTime.UtcNow });
            await db.SaveChangesAsync();
        }

        await app.Services.StartAnalyzerAsync(CancellationToken.None);

        await using var after = app.OpenDatabase();
        Assert.AreEqual(SnapshotStatus.Failed, (await after.Snapshots.SingleAsync()).Status);
    }

    [TestMethod]
    public async Task NoSecret_ReachesTheDatabase()
    {
        await using var app = await TestApp.StartAsync();
        await app.ImportAsync(Playlist);
        await app.ImportAsync(Panel);
        app.Provider.Failure = new FetchFailedException(FetchFailureKind.HttpStatus, "HTTP 500 from http://example.invalid/get.php?username=alice&password=s3cret");
        await app.ImportAsync(Playlist);

        Assert.IsTrue(app.Provider.Requests.Any(static r => r.Url.Contains("s3cret", StringComparison.Ordinal)), "the login must have been used");
        var stored = await app.AllStoredTextAsync();
        Assert.IsTrue(stored.Count > 100);
        foreach (var secret in new[] { "alice", "s3cret", "abc123" })
        {
            var leak = stored.FirstOrDefault(text => text.Contains(secret, StringComparison.OrdinalIgnoreCase));
            Assert.IsNull(leak, $"leaked: {leak}");
        }
    }
}
