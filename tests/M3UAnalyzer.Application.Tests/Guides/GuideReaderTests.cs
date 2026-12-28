using M3UAnalyzer.Application.Guides;
using M3UAnalyzer.Application.Tests.TestSupport;
using M3UAnalyzer.Data.Catalog;
using M3UAnalyzer.Domain.Sources;
using M3UAnalyzer.Ingestion.Fetching;
using Microsoft.Extensions.DependencyInjection;

namespace M3UAnalyzer.Application.Tests.Guides;

[TestClass]
public sealed class GuideReaderTests
{
    private static readonly string GuideFile = Path.Combine(AppContext.BaseDirectory, "Fixtures", "xmltv", "guide-small.xml");

    private static SourceConnection Playlist() => SourceConnection.ForPlaylistUrl("A", "http://example.invalid/list.m3u");

    private static GuideReader Reader(TestApp app) => app.Services.GetRequiredService<GuideReader>();

    [TestMethod]
    public async Task Xtream_UsesTheProvidersGuide()
    {
        await using var app = await TestApp.StartAsync();
        var connection = SourceConnection.ForXtream("A", "http://example.invalid:8080", "alice", "s3cret", allowPrivateNetwork: true);

        var download = await Reader(app).ReadAsync(connection, CancellationToken.None);

        Assert.IsNotNull(download);
        Assert.AreEqual(8, download.Guide.Stats.ParsedChannels);
        Assert.AreEqual(26, download.Guide.Stats.ParsedProgrammes);
        Assert.IsGreaterThan(0L, download.Bytes);
        var (url, policy) = app.Provider.Requests.Single();
        Assert.AreEqual("http://example.invalid:8080/xmltv.php?username=alice&password=s3cret", url);
        Assert.IsTrue(policy.AllowPrivateNetworks);
        Assert.AreEqual(0, Directory.GetFiles(app.Paths.TempDirectory).Length);
    }

    [TestMethod]
    public async Task GivenUrl_ReplacesTheProvidersGuide()
    {
        await using var app = await TestApp.StartAsync();
        var connection = SourceConnection.ForXtream("A", "http://example.invalid:8080", "alice", "s3cret").WithGuide("http://example.invalid/my-xmltv", null);

        await Reader(app).ReadAsync(connection, CancellationToken.None);

        Assert.AreEqual("http://example.invalid/my-xmltv", app.Provider.Requests.Single().Url);
    }

    [TestMethod]
    public async Task GuideFile_IsReadWithoutTheInternet()
    {
        await using var app = await TestApp.StartAsync();

        var download = await Reader(app).ReadAsync(Playlist().WithGuide(null, GuideFile), CancellationToken.None);

        Assert.AreEqual(new FileInfo(GuideFile).Length, download?.Bytes);
        Assert.AreEqual(0, app.Provider.Requests.Count);
    }

    [TestMethod]
    public async Task PlaylistWithoutAGuide_GivesNull()
    {
        await using var app = await TestApp.StartAsync();

        Assert.IsNull(await Reader(app).ReadAsync(Playlist(), CancellationToken.None));
        Assert.AreEqual(0, app.Provider.Requests.Count);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("<html>s3cret</html>")]
    [DataRow("not xml")]
    public async Task EmptyGuide_Fails_WithoutRepeatingIt(string answer)
    {
        await using var app = await TestApp.StartAsync();
        app.Provider.Overrides["xmltv/guide-small.xml"] = answer;

        var exception = await Assert.ThrowsExactlyAsync<FetchFailedException>(
            () => Reader(app).ReadAsync(Playlist().WithGuide("http://example.invalid/xmltv", null), CancellationToken.None));

        Assert.AreEqual("The guide contained no channels or programmes.", exception.Message);
    }

    [TestMethod]
    public async Task MissingFile_Fails_WithoutShowingThePath()
    {
        await using var app = await TestApp.StartAsync();
        var path = Path.Combine(app.Paths.DataDirectory, "s3cret.xml");

        var exception = await Assert.ThrowsExactlyAsync<FetchFailedException>(
            () => Reader(app).ReadAsync(Playlist().WithGuide(null, path), CancellationToken.None));

        Assert.AreEqual("The guide file was not found.", exception.Message);
    }

    [TestMethod]
    public async Task Figures_DescribeTheGuideAndTheCatalog()
    {
        await using var app = await TestApp.StartAsync();
        var connection = Playlist().WithGuide("http://example.invalid/xmltv", null);
        var import = await app.ImportAsync(connection);
        app.Provider.Overrides["xmltv/guide-small.xml"] = """
            <tv>
              <channel id="cnn.us"><display-name>CNN</display-name></channel>
              <channel id="bbc"><display-name>BBC News</display-name></channel>
              <programme start="20261015060000 +0000" stop="20261015080000 +0000" channel="cnn.us"><title>cnn</title></programme>
              <programme start="20261015080000 +0000" stop="20261015100000 +0000" channel="cnn.us"><title>No information</title></programme>
              <programme start="20261015100000 +0000" stop="20261015120000 +0000" channel="cnn.us"><title>NO INFORMATION</title></programme>
              <programme start="20261015080000 +0000" stop="20261015100000 +0000" channel="bbc"><title>No information</title></programme>
              <programme start="20261015100000 +0000" stop="20261015110000 +0000" channel="cnn.us"><title>See http://example.invalid/live/alice/s3cret/1.ts</title></programme>
              <programme start="20261015100000 +0000" stop="20261015110000 +0000" channel="bbc"><title>See http://example.invalid/live/alice/s3cret/1.ts</title></programme>
              <programme start="20261015110000 +0000" stop="20261015120000 +0000" channel="bbc"><title>Once only</title></programme>
            </tv>
            """;

        var download = await Reader(app).ReadAsync(connection, CancellationToken.None);
        var items = await app.Services.GetRequiredService<GuideQueries>().GetCandidatesAsync(import.SnapshotId, CancellationToken.None);
        var figures = GuideFigures.Build(download!.Guide, items);

        Assert.AreEqual(14, figures.LiveEntries);
        CollectionAssert.AreEquivalent(new[] { "GuideId=2", "SameName=1", "None=11" }, figures.Links.Select(static link => $"{link.Key}={link.Value}").ToArray());
        Assert.AreEqual(1, figures.NamedAfterChannel);
        Assert.AreEqual(2, figures.RepeatedTitles.Count);
        Assert.AreEqual(new RepeatedTitle("No information", 2, 3), figures.RepeatedTitles[0]);
        Assert.IsFalse(figures.RepeatedTitles[1].Title.Contains("s3cret", StringComparison.Ordinal), figures.RepeatedTitles[1].Title);
    }
}
