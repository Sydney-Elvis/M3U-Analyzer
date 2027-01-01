using M3UAnalyzer.Application.Guides;
using M3UAnalyzer.Application.Tests.TestSupport;
using M3UAnalyzer.Application.ViewModels;
using M3UAnalyzer.Data.Catalog;
using M3UAnalyzer.Domain.Imports;
using M3UAnalyzer.Domain.Sources;
using M3UAnalyzer.Ingestion.Fetching;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace M3UAnalyzer.Application.Tests.Guides;

[TestClass]
public sealed class GuideImportTests
{
    private static readonly SourceConnection Playlist = SourceConnection.ForPlaylistUrl("Playlist", "http://example.invalid/list.m3u");
    private static readonly SourceConnection WithGuide = Playlist.WithGuide("http://example.invalid/xmltv?key=s3cret", null);
    private static readonly SourceConnection Panel = SourceConnection.ForXtream("Panel", "http://example.invalid:8080", "alice", "s3cret");

    private static GuideQueries Guides(TestApp app) => app.Services.GetRequiredService<GuideQueries>();

    private static async Task<GuideOverview> OverviewAsync(TestApp app) => (await Guides(app).GetOverviewsAsync(CancellationToken.None)).Values.Single();

    /// <summary>Makes only the guide request behave differently.</summary>
    private static void OnGuide(TestApp app, Func<CancellationToken, Task> action) =>
        app.Provider.BeforeAnswer = token => app.Provider.Requests[^1].Url.Contains("xmltv", StringComparison.Ordinal) ? action(token) : Task.CompletedTask;

    [TestMethod]
    public async Task Import_AlsoStoresTheGuide()
    {
        await using var app = await TestApp.StartAsync();

        var result = await app.ImportAsync(Panel);

        Assert.AreEqual(SectionStatus.Ok, result.Guide?.Status, result.Guide?.Message);
        var stored = await Guides(app).GetGuideAsync(result.SnapshotId, CancellationToken.None);
        Assert.AreEqual((9, 26), (stored?.Channels.Count, stored?.Facts.Stats.ParsedProgrammes));
        Assert.IsTrue(stored?.Links.Count > 0);
        Assert.AreEqual((SectionStatus.Ok, 9, 4), ((await OverviewAsync(app)).Status, (await OverviewAsync(app)).Channels, (await OverviewAsync(app)).LiveEntries));
        Assert.AreEqual(GuideReader.MaxBytes, app.Provider.Requests[^1].Policy.MaxBytes);
        Assert.AreEqual(0, Directory.GetFiles(app.Paths.TempDirectory).Length);
    }

    [TestMethod]
    public async Task PlaylistWithoutAGuide_IsNotAFailure()
    {
        await using var app = await TestApp.StartAsync();

        var result = await app.ImportAsync(Playlist);

        Assert.AreEqual((SnapshotStatus.Complete, SectionStatus.NotRequested), (result.Status, result.Guide?.Status));
        Assert.IsNull((await OverviewAsync(app)).ReadUtc);
    }

    [TestMethod]
    public async Task FailedGuide_KeepsTheCatalog_AndHidesTheAddress()
    {
        await using var app = await TestApp.StartAsync();
        OnGuide(app, static _ => throw new FetchFailedException(FetchFailureKind.HttpStatus, "HTTP 500 from http://example.invalid/xmltv?username=alice&password=s3cret"));

        var result = await app.ImportAsync(WithGuide);

        Assert.AreEqual((SnapshotStatus.Complete, SectionStatus.Failed), (result.Status, result.Guide?.Status));
        Assert.IsFalse(result.Guide!.Message.Contains("s3cret", StringComparison.Ordinal), result.Guide.Message);
        Assert.IsFalse((await app.AllStoredTextAsync()).Any(static text => text.Contains("s3cret", StringComparison.Ordinal)));
        Assert.AreEqual(14, (await OverviewAsync(app)).LiveEntries);
    }

    [TestMethod]
    public async Task TooLargeGuide_SaysSo()
    {
        await using var app = await TestApp.StartAsync();
        OnGuide(app, static _ => throw new FetchFailedException(FetchFailureKind.TooLarge, "Response exceeded 1 bytes."));

        Assert.AreEqual("guide failed: The guide is larger than 2 GB.", (await app.ImportAsync(WithGuide)).Guide?.Message);
    }

    [TestMethod]
    public async Task CancelDuringTheGuide_KeepsTheCatalog()
    {
        await using var app = await TestApp.StartAsync();
        using var cancel = new CancellationTokenSource();
        OnGuide(app, token =>
        {
            cancel.Cancel();
            return Task.FromCanceled(token);
        });

        var result = await app.ImportAsync(WithGuide, cancel.Token);

        Assert.AreEqual((SnapshotStatus.Complete, "guide failed: Cancelled."), (result.Status, result.Guide?.Message));
        await using var db = app.OpenDatabase();
        Assert.AreEqual(result.SnapshotId, (await db.Sources.SingleAsync()).CurrentSnapshotId);
    }

    [TestMethod]
    public async Task GuideOnly_ReplacesTheGuide_AndAFailureKeepsTheOldOne()
    {
        await using var app = await TestApp.StartAsync();
        var first = await app.ImportAsync(WithGuide);
        app.Provider.Overrides["xmltv/guide-small.xml"] = """<tv><channel id="cnn.us"><display-name>CNN</display-name></channel></tv>""";

        var again = await app.Imports.ImportGuideAsync(first.SnapshotId, WithGuide, null, CancellationToken.None);
        Assert.AreEqual((SectionStatus.Ok, 1), (again.Status, (await OverviewAsync(app)).Channels));

        app.Provider.Failure = new FetchFailedException(FetchFailureKind.Network, "No network.");
        var failed = await app.Imports.ImportGuideAsync(first.SnapshotId, WithGuide, null, CancellationToken.None);
        Assert.AreEqual(SectionStatus.Failed, failed.Status);
        Assert.AreEqual((SectionStatus.Ok, 1), ((await OverviewAsync(app)).Status, (await OverviewAsync(app)).Channels));
    }

    [TestMethod]
    public async Task SourcesPage_DoesItAllWithoutTheCommandLine()
    {
        await using var app = await TestApp.StartAsync();
        var model = app.Services.GetRequiredService<SourcesViewModel>();
        model.Kind = SourcesViewModel.PlaylistKind;
        (model.Name, model.Address, model.Guide) = ("Playlist", "http://example.invalid/list.m3u", "http://example.invalid/xmltv?key=s3cret");
        await model.AddCommand.ExecuteAsync(null);
        Assert.AreEqual(string.Empty, model.Guide, "the form must not keep the address");

        await model.GuideCommand.ExecuteAsync(model.Sources[0]);
        Assert.AreEqual("Playlist: import its catalog first", model.Status);
        Assert.IsFalse(model.HasGuideFigures);

        await model.ImportCommand.ExecuteAsync(model.Sources[0]);
        Assert.AreEqual("Playlist: Complete, guide with 9 channels", model.Status);
        StringAssert.StartsWith(model.Sources[0].Guide, "Guide read just now, 9 channels. ");
        StringAssert.Contains(model.GuideFigures, "  programmes: 26 read");
        Assert.IsFalse(model.GuideFigures.Contains("example.invalid", StringComparison.Ordinal));

        await model.GuideCommand.ExecuteAsync(model.Sources[0]);
        Assert.AreEqual("Playlist: guide with 9 channels", model.Status);
    }

    [TestMethod]
    [DataRow("</tv>", "2 channels", false)]
    [DataRow("", "1 channels", true)]
    public async Task IncompleteGuide_IsUsed_ButSaysSo(string end, string channels, bool cutOff)
    {
        await using var app = await TestApp.StartAsync();
        app.Provider.Overrides["xmltv/guide-small.xml"] = """<tv><channel id="cnn.us"><display-name>CNN</display-name></channel><channel id="last"><display-name>Last</display-name></channel>""" + end;
        await app.ImportAsync(WithGuide);
        var model = app.Services.GetRequiredService<SourcesViewModel>();

        await model.RefreshAsync();

        // The element right before the break is lost too, as in Core.
        StringAssert.Contains(model.Sources[0].Guide, channels);
        Assert.AreEqual(cutOff, model.Sources[0].Guide.Contains("incomplete", StringComparison.Ordinal), model.Sources[0].Guide);
    }

    [TestMethod]
    public async Task BadGuideAddress_IsExplained()
    {
        await using var app = await TestApp.StartAsync();
        var model = app.Services.GetRequiredService<SourcesViewModel>();
        model.Kind = SourcesViewModel.PlaylistKind;
        (model.Name, model.Address, model.Guide) = ("Playlist", "http://example.invalid/list.m3u", "guide.xml");

        await model.AddCommand.ExecuteAsync(null);

        Assert.AreEqual("Guide file must be a full path to a file.", model.Status);
        Assert.AreEqual(0, model.Sources.Count);
    }
}
