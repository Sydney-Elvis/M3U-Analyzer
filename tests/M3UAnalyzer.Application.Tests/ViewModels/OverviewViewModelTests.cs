using M3UAnalyzer.Analysis.Interests;
using M3UAnalyzer.Application.Interests;
using M3UAnalyzer.Application.Tests.TestSupport;
using M3UAnalyzer.Application.ViewModels;
using M3UAnalyzer.Data.Sources;
using M3UAnalyzer.Domain.Sources;
using Microsoft.Extensions.DependencyInjection;

namespace M3UAnalyzer.Application.Tests.ViewModels;

[TestClass]
public sealed class OverviewViewModelTests
{
    /// <summary>A playlist with this many live entries, all in one group.</summary>
    private static async Task ImportAsync(TestApp app, string name, int entries)
    {
        var file = Path.Combine(app.Paths.DataDirectory, name + ".m3u");
        var lines = Enumerable.Range(1, entries).Select(i => $"#EXTINF:-1 group-title=\"News\",{name} Station {i}\nhttp://example.invalid/live/u/p/{i}.ts");
        await File.WriteAllTextAsync(file, "#EXTM3U\n" + string.Join('\n', lines) + "\n");
        await app.ImportAsync(SourceConnection.ForPlaylistFile(name, file));
    }

    private static async Task<OverviewViewModel> OpenAsync(TestApp app)
    {
        var model = app.Services.GetRequiredService<OverviewViewModel>();
        await model.RefreshAsync();
        return model;
    }

    private static string[] Texts(OverviewViewModel model, string key) =>
        model.Rows.Single(row => row.Key == key).Cells.Select(static cell => cell.Text).ToArray();

    private static string[] Names(OverviewViewModel model) => model.Columns.Select(static column => column.Name).ToArray();

    [TestMethod]
    public async Task NoCatalog_IsEmpty()
    {
        await using var app = await TestApp.StartAsync();

        var model = await OpenAsync(app);

        Assert.IsTrue(model.IsEmpty);
        Assert.AreEqual(0, model.Rows.Count);
    }

    [TestMethod]
    public async Task TwoSources_StandSideBySide_AndUnusedColumnsStayBlank()
    {
        await using var app = await TestApp.StartAsync();
        await ImportAsync(app, "Alpha", 3);
        await ImportAsync(app, "Beta", 5);

        var model = await OpenAsync(app);

        Assert.IsFalse(model.IsEmpty);
        CollectionAssert.AreEqual(new[] { "Alpha", "Beta", "", "" }, Names(model));
        CollectionAssert.AreEqual(new[] { "3", "5", "", "" }, Texts(model, "section-live"));
        Assert.AreEqual("Live entries", model.Rows.Single(static row => row.Key == "section-live").Title);
        CollectionAssert.AreEqual(new[] { "Unknown", "Unknown", "", "" }, Texts(model, "account-connections"));
        CollectionAssert.AreEqual(new[] { "Contents", "Account", "Guide", "Quality" }, model.Rows.Where(static row => row.IsHeading).Select(static row => row.Title).ToArray());
        Assert.IsTrue(model.Columns[0].HasFixedName);
        Assert.IsFalse(model.Columns[0].CanChoose);
        StringAssert.StartsWith(model.Columns[0].State, "Imported ");
    }

    [TestMethod]
    public async Task ChosenRow_ShowsMeaningAndExamples()
    {
        await using var app = await TestApp.StartAsync();
        await ImportAsync(app, "Alpha", 1);
        await ImportAsync(app, "Beta", 2);
        var model = await OpenAsync(app);

        model.Selected = model.Rows.Single(static row => row.Key == "Q001");
        Assert.AreEqual("Groups with a single item: Groups containing exactly one entry, out of all groups.\nAlpha: News", model.SelectedText);

        model.Selected = model.Rows.First(static row => row.IsHeading);
        Assert.AreEqual("Choose a row to see what it means.", model.SelectedText);
    }

    [TestMethod]
    public async Task MoreThanFour_CanBeChosen_AndAShownOneChangesPlaces()
    {
        await using var app = await TestApp.StartAsync();
        foreach (var (name, i) in new[] { "A", "B", "C", "D", "E" }.Select(static (name, i) => (name, i)))
        {
            await ImportAsync(app, name, i + 1);
        }

        var model = await OpenAsync(app);
        Assert.IsTrue(model.Columns.All(static column => column.CanChoose));
        CollectionAssert.AreEqual(new[] { "A", "B", "C", "D" }, Names(model));

        await model.ChooseAsync(model.Columns[0], model.Sources[4]);
        CollectionAssert.AreEqual(new[] { "E", "B", "C", "D" }, Names(model));
        CollectionAssert.AreEqual(new[] { "5", "2", "3", "4" }, Texts(model, "section-live"));

        await model.ChooseAsync(model.Columns[0], model.Sources[1]);
        CollectionAssert.AreEqual(new[] { "B", "E", "C", "D" }, Names(model));
        CollectionAssert.AreEqual(new[] { "2", "5", "3", "4" }, Texts(model, "section-live"));

        await model.RefreshAsync();
        CollectionAssert.AreEqual(new[] { "B", "E", "C", "D" }, Names(model), "the choice is kept");
    }

    [TestMethod]
    public async Task ImportAndDelete_AreSeenOnTheNextVisit()
    {
        await using var app = await TestApp.StartAsync();
        await ImportAsync(app, "Alpha", 3);
        await ImportAsync(app, "Beta", 5);
        var model = await OpenAsync(app);
        var row = model.Rows.Single(static r => r.Key == "section-live");

        await ImportAsync(app, "Beta", 6);
        await model.RefreshAsync();
        CollectionAssert.AreEqual(new[] { "3", "6", "", "" }, Texts(model, "section-live"));
        Assert.AreSame(row, model.Rows.Single(static r => r.Key == "section-live"), "rows are updated, not replaced");

        var repository = app.Services.GetRequiredService<SourceRepository>();
        foreach (var source in model.Sources.ToList())
        {
            await repository.DeleteAsync(source.Id, CancellationToken.None);
        }

        await model.RefreshAsync();
        Assert.IsTrue(model.IsEmpty);
        Assert.AreEqual(0, model.Rows.Count);
    }

    [TestMethod]
    public async Task Guide_IsRated_AndAGuideFetchedAgainIsSeen()
    {
        await using var app = await TestApp.StartAsync();
        await ImportAsync(app, "Alpha", 3);
        var model = await OpenAsync(app);
        Assert.AreEqual("Unknown", Texts(model, "guide-full")[0], "no guide is not the same as an empty one");

        var now = DateTime.UtcNow;
        string Channel(int i, string title) => $"""
            <channel id="{i}"><display-name>Alpha Station {i}</display-name></channel>
            <programme start="{now.AddHours(-1):yyyyMMddHHmmss} +0000" stop="{now.AddHours(30.5):yyyyMMddHHmmss} +0000" channel="{i}"><title>{title}</title></programme>
            """;
        app.Provider.Overrides["xmltv/guide-small.xml"] = $"<tv>{Channel(1, "Real Show")}{Channel(2, "No Game Today")}</tv>";
        var connection = SourceConnection.ForPlaylistUrl("Alpha", "http://example.invalid/list.m3u").WithGuide("http://example.invalid/xmltv", null);
        await app.Imports.ImportGuideAsync(model.Sources[0].CurrentSnapshotId!, connection, null, CancellationToken.None);
        await model.RefreshAsync();

        Assert.AreEqual("1 (33.3%)", Texts(model, "guide-full")[0]);
        Assert.AreEqual("1 (33.3%)", Texts(model, "guide-filler")[0]);
        Assert.AreEqual("1 (33.3%)", Texts(model, "guide-none")[0]);
        Assert.AreEqual("30 hours ahead", Texts(model, "guide-reach")[0]);
        Assert.AreEqual("1 without a guide channel, 0 with an empty one\nAlpha Station 3", model.Rows.Single(static row => row.Key == "guide-none").Cells[0].Detail);
    }

    [TestMethod]
    public async Task SectionNotImported_IsNeverShownAsZero()
    {
        await using var app = await TestApp.StartAsync();
        app.Provider.Overrides["xtream/live_streams.json"] = "not json";
        await app.ImportAsync(SourceConnection.ForXtream("Broken", "http://example.invalid:8080", "alice", "s3cret"));

        var model = await OpenAsync(app);

        Assert.AreEqual("Failed", Texts(model, "section-live")[0]);
        foreach (var rule in new[] { "Q006", "Q007", "Q008", "Q011" })
        {
            Assert.AreEqual("Unknown", Texts(model, rule)[0], rule);
        }

        Assert.AreNotEqual("Unknown", Texts(model, "Q004")[0], "movies and series were imported");
    }

    private static async Task OpenAsync(OverviewViewModel model, string key, int column = 0)
    {
        model.Selected = model.Rows.Single(row => row.Key == key);
        Assert.IsTrue(model.Columns[column].CanOpen, key);
        await model.OpenCommand.ExecuteAsync(model.Columns[column]);
        Assert.AreEqual(string.Empty, model.Status);
        Assert.IsTrue(model.Drill.IsOpen, key);
    }

    /// <summary>The number in front of a percentage, as a whole number.</summary>
    private static int Number(string text) => int.Parse(text.Split(' ')[0], System.Globalization.NumberStyles.AllowThousands, System.Globalization.CultureInfo.InvariantCulture);

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task EveryCount_OpensToExactlyThatMany(bool panel)
    {
        await using var app = await TestApp.StartAsync();
        await app.ImportAsync(panel
            ? SourceConnection.ForXtream("Source", "http://example.invalid:8080", "alice", "s3cret")
            : SourceConnection.ForPlaylistUrl("Source", "http://example.invalid/list.m3u").WithGuide("http://example.invalid/xmltv", null));
        var model = await OpenAsync(app);
        var opened = 0;

        foreach (var row in model.Rows.Where(static row => !row.IsHeading && !row.Key.StartsWith("account", StringComparison.Ordinal) && row.Key != "guide-reach").ToList())
        {
            var text = row.Cells[0].Text;
            model.Selected = row;
            var counted = char.IsDigit(text[0]) && Number(text) > 0;
            Assert.AreEqual(counted, model.Columns[0].CanOpen, $"{row.Key}: {text}");
            if (!counted)
            {
                continue;
            }

            await OpenAsync(model, row.Key);
            opened++;
            StringAssert.EndsWith(model.Drill.Path[0].Title, $": {Number(text):N0}", row.Key);
            var bySet = row.Key is "Q001" or "Q002" or "Q003" or "Q009" or "Q010" or "Q011";
            Assert.AreEqual(Number(text), bySet ? model.Drill.Rows.Count : model.Drill.Rows.Sum(static line => line.Value.Length > 0 && char.IsDigit(line.Value[0]) ? Number(line.Value) : 1), row.Key);
        }

        Assert.IsTrue(opened >= 5, $"only {opened} numbers were opened");
        Assert.IsFalse(model.Columns[1].CanOpen, "an unused column has nothing to open");
    }

    [TestMethod]
    public async Task ANumber_CanBeFollowedDownToTheEntry_AndBack()
    {
        await using var app = await TestApp.StartAsync();
        var file = Path.Combine(app.Paths.DataDirectory, "Alpha.m3u");
        await File.WriteAllTextAsync(file, """
            #EXTM3U
            #EXTINF:-1 group-title="News",US | Orbit News HD
            http://example.invalid/live/u/p/1.ts
            #EXTINF:-1 group-title="Ultra",US | Orbit News 4K
            http://example.invalid/live/u/p/2.ts
            #EXTINF:-1 group-title="News",US | Summit TV
            http://example.invalid/live/u/p/3.ts
            """);
        await app.ImportAsync(SourceConnection.ForPlaylistFile("Alpha", file));
        var model = await OpenAsync(app);
        await OpenAsync(model, "section-live");
        var drill = model.Drill;

        async Task Down(string title) => await drill.OpenAsync(drill.Rows.Single(row => row.Title == title));
        await Down("Channel entries");
        await Down("Different channels");
        Assert.AreEqual("Alpha › Live entries: 3 › Channel entries: 3 › Different channels: 2", string.Join(' ', drill.Path.Select(static step => step.Title)));

        drill.View = "By country";
        while (drill.Rows.Any(static row => row.Title != "US"))
        {
            await Task.Delay(5);
        }

        await Down("US");
        await Down("US | Orbit News HD");
        CollectionAssert.AreEqual(
            new[] { "US | Orbit News HD HD News  ·  Counted as the title: it comes first.", "US | Orbit News 4K UHD Ultra  ·  Extra copy: says the same as \"US | Orbit News HD\"." },
            drill.Rows.Select(static row => $"{row.Title} {row.Value} {row.Detail}").ToArray());

        await drill.GoToCommand.ExecuteAsync(drill.Path[1]);
        Assert.AreEqual(2, drill.Path.Count);
        await drill.BackCommand.ExecuteAsync(null);
        await drill.BackCommand.ExecuteAsync(null);
        Assert.IsTrue(drill.IsClosed);
    }

    [TestMethod]
    public async Task AnOpenedNumber_IsClosedWhenTheCatalogChanges()
    {
        await using var app = await TestApp.StartAsync();
        await ImportAsync(app, "Alpha", 3);
        var model = await OpenAsync(app);
        await OpenAsync(model, "section-live");

        await model.RefreshAsync();
        Assert.IsTrue(model.Drill.IsOpen, "nothing changed");

        await ImportAsync(app, "Alpha", 4);
        await model.RefreshAsync();
        Assert.IsFalse(model.Drill.IsOpen);
    }

    private static async Task ImportMixedAsync(TestApp app, string name = "Alpha")
    {
        var file = Path.Combine(app.Paths.DataDirectory, name + ".m3u");
        (string Group, string Title, string Path)[] entries =
        [
            ("USA | News", "Orbit News", "live/u/p/1.ts"), ("USA | News", "Summit TV", "live/u/p/2.ts"), ("ITALY", "Orbit Uno", "live/u/p/3.ts"),
            ("Canada", "CA | (IT) Orbit Due", "live/u/p/4.ts"), ("Favourites", "Harbor TV", "live/u/p/5.ts"), ("24/7 | Drama", "Lake House", "live/u/p/6.ts"),
            ("IT | Movies", "Copper Sky (2019)", "movie/u/p/7.mp4"), ("Comedy", "Red Cup (2019)", "movie/u/p/8.mp4"), ("Shows", "Blue Cup S01E01", "series/u/p/9.mp4"),
        ];
        await File.WriteAllTextAsync(file, "#EXTM3U\n" + string.Concat(entries.Select(static entry => $"#EXTINF:-1 group-title=\"{entry.Group}\",{entry.Title}\nhttp://example.invalid/{entry.Path}\n")));
        await app.ImportAsync(SourceConnection.ForPlaylistFile(name, file));
    }

    private static void Pick(OverviewViewModel model, string name, bool picked = true) => model.Interests.Rows.Single(row => row.IsChoice && row.Name == name).IsPicked = picked;

    private static string ForYou(OverviewViewModel model) =>
        string.Join(" | ", model.Rows.Where(static row => row.Key.StartsWith("interest", StringComparison.Ordinal)).Select(static row => row.Cells[0].Text));

    [TestMethod]
    public async Task Picks_CountWhatIsForYou_AndLeaveTheOtherRowsAlone()
    {
        await using var app = await TestApp.StartAsync();
        await ImportMixedAsync(app);
        var model = await OpenAsync(app);
        var before = model.Rows.ToArray();
        var texts = before.Select(static row => row.Cells[0].Text).ToArray();
        Assert.AreEqual("Contents", before[0].Title, "no picks: the page is as it was");
        Assert.AreEqual("Choose what you're interested in…", model.Interests.Summary);

        await model.Interests.ToggleCommand.ExecuteAsync(null);
        Pick(model, "Italian");
        Assert.AreEqual("2 (40.0%) | 2 (40.0%) | 1 (20.0%) | 1 | None labelled", ForYou(model));
        Assert.AreEqual(("For you", "I'm interested in: Italian"), (model.Rows[0].Title, model.Interests.Summary));
        CollectionAssert.AreEqual(before, model.Rows.Skip(6).ToArray());
        CollectionAssert.AreEqual(texts, before.Select(static row => row.Cells[0].Text).ToArray());

        Pick(model, "United States");
        Assert.AreEqual("4 (80.0%) | 0 (0.0%) | 1 (20.0%) | 1 | None labelled", ForYou(model));

        await model.Interests.CloseCommand.ExecuteAsync(null);
        await OpenAsync(model, "interest-live");
        Assert.AreEqual("Alpha › Channels for you: 4", string.Join(' ', model.Drill.Path.Select(static step => step.Title)));
        Assert.AreEqual(4, model.Drill.Rows.Count);

        await model.Interests.ClearCommand.ExecuteAsync(null);
        Assert.IsFalse(model.Drill.IsOpen, "the opened number was about the old picks");
        CollectionAssert.AreEqual(before, model.Rows.ToArray());
        Assert.IsNull(model.Selected);
    }

    [TestMethod]
    public async Task Picks_AreOfferedFromWhatTheSourcesHave_AndCanBeSearched()
    {
        await using var app = await TestApp.StartAsync();
        await ImportMixedAsync(app);
        var model = await OpenAsync(app);
        await model.Interests.ToggleCommand.ExecuteAsync(null);

        Assert.AreEqual(
            "Languages: | English 2 channels | Italian 2 channels | Countries: | United States 2 channels | Canada 1 channel | Italy 1 channel",
            string.Join(" | ", model.Interests.Rows.Select(static row => row.IsHeading ? row.Name + ":" : $"{row.Name} {row.Detail}")));

        model.Interests.SearchText = "ital";
        Assert.AreEqual("Languages,Italian,Countries,Italy", string.Join(',', model.Interests.Rows.Select(static row => row.Name)));
        Pick(model, "Italy");
        model.Interests.SearchText = string.Empty;
        Assert.IsTrue(model.Interests.Rows.Single(static row => row.Name == "Italy").IsPicked);
        Pick(model, "Italy", picked: false);
        Assert.AreEqual("Contents", model.Rows[0].Title);
    }

    [TestMethod]
    public async Task Picks_SayUnknownForWhatWasNotImported()
    {
        await using var app = await TestApp.StartAsync();
        app.Provider.Overrides["xtream/live_streams.json"] = "not json";
        await app.ImportAsync(SourceConnection.ForXtream("Broken", "http://example.invalid:8080", "alice", "s3cret"));
        var store = app.Services.GetRequiredService<InterestStore>();
        store.Save(new PickSet([Analysis.Interests.Pick.Parse("language:it")!]));

        var model = await OpenAsync(app);

        StringAssert.StartsWith(ForYou(model), "Unknown | Unknown | Unknown | ");
        model.Selected = model.Rows[1];
        Assert.IsFalse(model.Columns[0].CanOpen);
    }

    [TestMethod]
    public async Task DamagedPicks_AreReportedOnThePage()
    {
        await using var app = await TestApp.StartAsync();
        await ImportAsync(app, "Alpha", 1);
        await File.WriteAllTextAsync(Path.Combine(app.Paths.DataDirectory, "interests.json"), "not json");

        var model = await OpenAsync(app);

        StringAssert.StartsWith(model.Status, "Your interests could not be read");
        Assert.AreEqual("Contents", model.Rows[0].Title);
    }
}
