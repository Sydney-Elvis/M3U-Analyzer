using System.Diagnostics;
using M3UAnalyzer.Data.Catalog;
using M3UAnalyzer.Data.Entities;
using M3UAnalyzer.Data.Snapshots;
using M3UAnalyzer.Data.Tests.TestSupport;
using M3UAnalyzer.Domain.Catalog;
using M3UAnalyzer.Domain.Epg;
using M3UAnalyzer.Domain.Imports;
using Microsoft.Data.Sqlite;

namespace M3UAnalyzer.Data.Tests.Catalog;

[TestClass]
public sealed class GuideStoreTests
{
    private static readonly GuideFacts Facts = new(Seed.Start, 1234, new EpgParseStats(9, 8, 28, 26, true), 3, TitleFingerprint.Version);

    private static GuideChannelData Channel(string id, string name, int programmes) => new(id, name, true, Enumerable.Range(0, programmes)
        .Select(static i => new GuideProgramme(new DateTimeOffset(Seed.Start).AddMinutes(30 * i), new DateTimeOffset(Seed.Start).AddMinutes(30 * (i + 1)), (uint)i, i % 2 == 0)).ToList());

    private static async Task<(string Snapshot, long[] Items)> CatalogAsync(TempDatabase database, string source, int items = 2)
    {
        var snapshot = await Seed.SnapshotAsync(database, source);
        await using var db = database.CreateContext();
        var rows = Enumerable.Range(0, items).Select(i => new ItemEntity { SnapshotId = snapshot, Ordinal = i, ContentType = ContentType.Live, RawTitle = $"T{i}", DisplayTitle = $"T{i}" }).ToArray();
        db.Items.AddRange(rows);
        await db.SaveChangesAsync();
        return (snapshot, rows.Select(static row => row.Id).ToArray());
    }

    private static async Task<long> CountAsync(TempDatabase database) =>
        (long)(await database.ScalarAsync("SELECT (SELECT COUNT(*) FROM Guides) + (SELECT COUNT(*) FROM GuideChannels) + (SELECT COUNT(*) FROM GuideLinks);"))!;

    [TestMethod]
    public async Task Guide_ComesBackAsItWasWritten()
    {
        await using var database = await TempDatabase.CreateAsync();
        var (snapshot, items) = await CatalogAsync(database, await Seed.SourceAsync(database));
        GuideChannelData[] channels = [Channel("cnn.us", "CNN", 3), Channel("CNN.us", "Other case", 0)];

        await new GuideWriter(database.ConnectionString).WriteAsync(snapshot, Facts, channels,
            [new GuideLink(items[0], "CNN.us", GuideLinkRule.GuideId, false), new GuideLink(items[1], "cnn.us", GuideLinkRule.ReadName, true)], CancellationToken.None);
        var guide = await new GuideQueries(database.ConnectionString).GetGuideAsync(snapshot, CancellationToken.None);

        Assert.IsNotNull(guide);
        Assert.AreEqual(Facts, guide.Facts);
        Assert.AreEqual(DateTimeKind.Utc, guide.Facts.ReadUtc.Kind);
        Assert.AreEqual(2, guide.Channels.Count);
        Assert.AreEqual("Other case", guide.Channels[guide.Links[items[0]].ChannelRow].Name);
        var second = guide.Links[items[1]];
        Assert.AreEqual((GuideLinkRule.ReadName, true), (second.Rule, second.Approximate));
        CollectionAssert.AreEqual(channels[0].Programmes.ToArray(), guide.Channels[second.ChannelRow].Programmes.ToArray());
    }

    [TestMethod]
    public async Task NoGuide_IsNull()
    {
        await using var database = await TempDatabase.CreateAsync();
        var (snapshot, _) = await CatalogAsync(database, await Seed.SourceAsync(database));

        Assert.IsNull(await new GuideQueries(database.ConnectionString).GetGuideAsync(snapshot, CancellationToken.None));
    }

    [TestMethod]
    public async Task AddressesInNames_AreRedacted_AndLinksStillFindTheirChannel()
    {
        await using var database = await TempDatabase.CreateAsync();
        var (snapshot, items) = await CatalogAsync(database, await Seed.SourceAsync(database));
        const string Address = "http://example.invalid/live/alice/s3cret/1.ts";

        await new GuideWriter(database.ConnectionString).WriteAsync(snapshot, Facts, [Channel(Address, "See " + Address, 1)], [new GuideLink(items[0], Address, GuideLinkRule.GuideId, false)], CancellationToken.None);

        var guide = await new GuideQueries(database.ConnectionString).GetGuideAsync(snapshot, CancellationToken.None);
        var channel = guide!.Channels[guide.Links[items[0]].ChannelRow];
        Assert.IsFalse((channel.XmltvChannelId + channel.Name).Contains("s3cret", StringComparison.Ordinal), channel.Name);
    }

    [TestMethod]
    public async Task FailedWrite_LeavesNothingBehind()
    {
        await using var database = await TempDatabase.CreateAsync();
        var (snapshot, _) = await CatalogAsync(database, await Seed.SourceAsync(database));

        await Assert.ThrowsExactlyAsync<SqliteException>(() => new GuideWriter(database.ConnectionString)
            .WriteAsync(snapshot, Facts, [Channel("a", "A", 1)], [new GuideLink(999, "a", GuideLinkRule.GuideId, false)], CancellationToken.None));

        Assert.AreEqual(0L, await CountAsync(database));
    }

    [TestMethod]
    public async Task FailedSnapshot_LosesItsGuide_AndNoOther()
    {
        await using var database = await TempDatabase.CreateAsync();
        var source = await Seed.SourceAsync(database);
        var (first, firstItems) = await CatalogAsync(database, source);
        var (second, secondItems) = await CatalogAsync(database, source);
        foreach (var (snapshot, item) in new[] { (first, firstItems[0]), (second, secondItems[0]) })
        {
            await new GuideWriter(database.ConnectionString).WriteAsync(snapshot, Facts, [Channel("a", "A", 1)], [new GuideLink(item, "a", GuideLinkRule.GuideId, false)], CancellationToken.None);
        }

        var status = await new SnapshotService(new TestContextFactory(database), new FixedTimeProvider(Seed.Start)).FinishAsync(second, new SnapshotFinish(FatalError: "x"), CancellationToken.None);

        Assert.AreEqual(SnapshotStatus.Failed, status);
        Assert.AreEqual(3L, await CountAsync(database));
        Assert.IsNotNull(await new GuideQueries(database.ConnectionString).GetGuideAsync(first, CancellationToken.None));
    }

    [TestMethod]
    public async Task LargeGuide_IsFastAndSmall()
    {
        await using var database = await TempDatabase.CreateAsync();
        var (snapshot, _) = await CatalogAsync(database, await Seed.SourceAsync(database));
        var channels = Enumerable.Range(0, 5_000).Select(static i => Channel($"c{i}", $"Channel {i}", 100)).ToList();
        var timer = Stopwatch.StartNew();

        await new GuideWriter(database.ConnectionString).WriteAsync(snapshot, Facts, channels, [], CancellationToken.None);
        var written = timer.ElapsedMilliseconds;
        var guide = await new GuideQueries(database.ConnectionString).GetGuideAsync(snapshot, CancellationToken.None);

        Console.WriteLine($"written in {written} ms, read in {timer.ElapsedMilliseconds - written} ms");
        Assert.AreEqual(500_000, guide!.Channels.Values.Sum(static channel => channel.Programmes.Count));
        Assert.AreEqual(6_000_000L, await database.ScalarAsync("SELECT SUM(LENGTH(Programmes)) FROM GuideChannels;"));
        Assert.IsLessThan(10d, timer.Elapsed.TotalSeconds);
    }
}
