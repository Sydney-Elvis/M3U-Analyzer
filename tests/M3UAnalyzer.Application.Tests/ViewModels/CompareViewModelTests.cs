using M3UAnalyzer.Analysis.Interests;
using M3UAnalyzer.Analysis.Matching;
using M3UAnalyzer.Application.Comparing;
using M3UAnalyzer.Application.Interests;
using M3UAnalyzer.Application.Tests.TestSupport;
using M3UAnalyzer.Application.ViewModels;
using M3UAnalyzer.Data.Catalog;
using M3UAnalyzer.Domain.Imports;
using M3UAnalyzer.Domain.Sources;
using Microsoft.Extensions.DependencyInjection;

namespace M3UAnalyzer.Application.Tests.ViewModels;

[TestClass]
public sealed class CompareViewModelTests
{
    private const string First = """
        #EXTM3U
        #EXTINF:-1 group-title="News",US | Orbit News HD
        http://example.invalid/live/u/p/1.ts
        #EXTINF:-1 group-title="News",US | Summit TV
        http://example.invalid/live/u/p/2.ts
        #EXTINF:-1 group-title="Films",=Copper Sky - 2019
        http://example.invalid/movie/u/p/3.mp4
        """;

    private const string Second = """
        #EXTM3U
        #EXTINF:-1 group-title="News",US: Orbit News HD
        http://example.invalid/live/u/p/9.ts
        #EXTINF:-1 group-title="News",US| Summit TV (East)
        http://example.invalid/live/u/p/8.ts
        #EXTINF:-1 group-title="Films",4K Copper Sky (2019)
        http://example.invalid/movie/u/p/7.mp4
        """;

    private const string Third = """
        #EXTM3U
        #EXTINF:-1 group-title="News",US | Orbit News 4K
        http://example.invalid/live/u/p/9.ts
        #EXTINF:-1 group-title="News",US | Orbit News
        http://example.invalid/live/u/p/10.ts
        #EXTINF:-1 group-title="News",US | Harbor TV
        http://example.invalid/live/u/p/8.ts
        """;

    private static async Task<(TestApp App, CompareViewModel Model)> ComparedAsync(params string[] playlists)
    {
        var app = await TestApp.StartAsync();
        foreach (var (text, i) in (playlists.Length == 0 ? [First, Second] : playlists).Select(static (text, i) => (text, i)))
        {
            var name = new[] { "Alpha", "Beta", "Gamma", "Theta", "Zeta" }[i];
            var file = Path.Combine(app.Paths.DataDirectory, name + ".m3u");
            await File.WriteAllTextAsync(file, text);
            await app.ImportAsync(SourceConnection.ForPlaylistFile(name, file));
        }

        var model = app.Services.GetRequiredService<CompareViewModel>();
        await model.RefreshAsync();
        await model.CompareCommand.ExecuteAsync(null);
        return (app, model);
    }

    private static TotalRow Total(CompareViewModel model, string heading, string label)
    {
        var rows = model.LeftTotals.Concat(model.RightTotals).ToList();
        return rows.Skip(rows.FindIndex(row => row.IsHeading && row.Label == heading)).First(row => row.Label == label);
    }

    private static string Cells(CompareViewModel model, string heading, string label) =>
        string.Join('|', Total(model, heading, label).Cells.Where(static cell => cell.IsUsed).Select(static cell => cell.Text));

    private static string Show(CompareViewModel model) => string.Join('\n', model.Rows.Select(static row =>
        $"{row.Name}: {row.Result} [{string.Join(' ', row.Cells.Where(static cell => cell.IsUsed).Select(static cell => cell.Text))}]"));

    [TestMethod]
    public async Task Compare_SummarisesAndExplains()
    {
        var (app, model) = await ComparedAsync();
        await using var _ = app;

        Assert.AreEqual(("2|2", "0|0", "0|0", "1|1"), (Cells(model, "Channels", "Has"), Cells(model, "Channels", "Only here"), Cells(model, "Channels", "Missing here"), Cells(model, "Channels", "Unsure")));
        Assert.AreEqual("""
            US | Orbit News HD: In all [HD HD]
            US | Summit TV: Unsure [Yes Maybe]
            =Copper Sky - 2019: In all, other quality [Yes UHD]
            """.ReplaceLineEndings("\n"), Show(model));
        Assert.AreEqual(("0 / 0 / 1 / 0|0 / 0 / 1 / 0", "0|1"), (Cells(model, "Channels", "4K / FHD / HD / SD"), Cells(model, "Movies", "Advertised as 4K")));
        CollectionAssert.AreEqual(new[] { "Alpha", "Beta", "", "" }, model.Columns.Select(static column => column.Name).ToArray());
    }

    [TestMethod]
    public async Task ThreeSources_StandSideBySide()
    {
        var (app, model) = await ComparedAsync(First, Second, Third);
        await using var _ = app;

        Assert.AreEqual(("2|2|2", "0|0|1", "1|1|0", "1|1|0"), (Cells(model, "Channels", "Has"), Cells(model, "Channels", "Only here"), Cells(model, "Channels", "Missing here"), Cells(model, "Channels", "Unsure")));
        Assert.AreEqual("""
            US | Harbor TV: Only in Gamma [– – Yes]
            US | Orbit News HD: In all, other quality [HD HD UHD]
            US | Summit TV: Unsure [Yes Maybe –]
            =Copper Sky - 2019: Missing from Gamma, other quality [Yes UHD –]
            """.ReplaceLineEndings("\n"), Show(model));
        Assert.AreEqual("0|0|1", Cells(model, "Movies", "Missing here"), "a playlist without movies has none; it is not unknown");

        foreach (var (filter, rows) in new[] { ("In all", 1), ("Only in Gamma", 1), ("Only in Alpha", 0), ("Missing from Alpha", 1), ("Missing from Gamma", 1), ("Quality differs", 2), ("Unsure", 1) })
        {
            model.Result = filter;
            Assert.AreEqual(rows, model.Rows.Count, filter);
        }
    }

    [TestMethod]
    public async Task OneOrFiveSources_CannotBeCompared_AndFourAreTickedAtFirst()
    {
        var (app, model) = await ComparedAsync(First, Second, Third, First, Second);
        await using var _ = app;

        CollectionAssert.AreEqual(new[] { true, true, true, true, false }, model.Choices.Select(static choice => choice.IsChosen).ToArray());
        model.Choices[4].IsChosen = true;
        await model.CompareCommand.ExecuteAsync(null);
        Assert.AreEqual("Tick two to four sources, then Compare.", model.Status);

        foreach (var choice in model.Choices.Skip(1))
        {
            choice.IsChosen = false;
        }

        await model.CompareCommand.ExecuteAsync(null);
        Assert.AreEqual("Tick two to four sources, then Compare.", model.Status);

        await model.RefreshAsync();
        CollectionAssert.AreEqual(new[] { true, false, false, false, false }, model.Choices.Select(static choice => choice.IsChosen).ToArray(), "the ticks are kept");
    }

    [TestMethod]
    public async Task Answers_AreRememberedAndCanBeForgotten()
    {
        var (app, model) = await ComparedAsync();
        await using var _ = app;

        model.Selected = model.Rows.Single(static r => r.Result == "Unsure");
        await model.ConfirmCommand.ExecuteAsync(null);
        await model.CompareCommand.ExecuteAsync(null);
        model.Selected = model.Rows.Single(static r => r.Result == "In all (yours)" && r.Name.Contains("Summit", StringComparison.Ordinal));
        Assert.IsFalse(model.ConfirmCommand.CanExecute(null), "it was confirmed already");
        await model.ForgetCommand.ExecuteAsync(null);
        model.Selected = model.Rows.Single(static r => r.Result == "Unsure");
        await model.RejectCommand.ExecuteAsync(null);

        Assert.AreEqual((4, 1), (model.Rows.Count, model.AnswerCount), "the rejected pair is now two rows");
        await model.ClearAnswersCommand.ExecuteAsync(null);
        Assert.AreEqual((3, 0), (model.Rows.Count, model.AnswerCount));
    }

    [TestMethod]
    public async Task Rejected_CanBeForgottenAlone()
    {
        var (app, model) = await ComparedAsync();
        await using var _ = app;
        model.Selected = model.Rows.Single(static r => r.Result == "Unsure");
        await model.RejectCommand.ExecuteAsync(null);

        model.Selected = model.Rows.First(static r => r.Name == "US | Summit TV");
        StringAssert.StartsWith(model.SelectedLink?.Text, "You said these are not the same");
        await model.ForgetCommand.ExecuteAsync(null);

        Assert.AreEqual((3, 0), (model.Rows.Count, model.AnswerCount));
    }

    [TestMethod]
    public async Task AnAnswerAmongThree_CountsForTwo()
    {
        var (app, model) = await ComparedAsync(First, Second, Third);
        await using var _ = app;
        model.Selected = model.Rows.Single(static r => r.Result == "Unsure");
        await model.ConfirmCommand.ExecuteAsync(null);

        model.Choices[2].IsChosen = false;
        await model.CompareCommand.ExecuteAsync(null);

        Assert.AreEqual("0|0", Cells(model, "Channels", "Unsure"));
    }

    [TestMethod]
    public async Task Totals_OpenWhatTheyCounted()
    {
        var (app, model) = await ComparedAsync(First, Second, Third);
        await using var _ = app;

        await model.OpenTotalCommand.ExecuteAsync(Total(model, "Channels", "Missing here").Cells[0]);
        Assert.AreEqual(("Channels missing from Alpha", "US | Harbor TV"), (model.OpenedText, model.Rows.Single().Name));
        await model.ShowAllCommand.ExecuteAsync(null);
        Assert.AreEqual(4, model.Rows.Count);

        await model.OpenTotalCommand.ExecuteAsync(Total(model, "Channels", "Only here").Cells[2]);
        Assert.IsTrue(model.Drill.IsOpen);
        CollectionAssert.AreEqual(new[] { "Gamma › Different channels in Gamma: 2", "› Only in Gamma: 1" }, model.Drill.Path.Select(static step => step.Title).ToArray());
        Assert.AreEqual("US | Harbor TV", model.Drill.Rows.Single().Title);

        Assert.IsFalse(Total(model, "Channels", "Only here").Cells[0].CanOpen, "there is nothing behind a zero");
        await model.CompareCommand.ExecuteAsync(null);
        Assert.IsFalse(model.Drill.IsOpen, "the numbers belong to the old comparison");
    }

    [TestMethod]
    public async Task Export_HasNoAddresses_AndNoFormulas()
    {
        var (app, model) = await ComparedAsync(First, Second, Third);
        await using var _ = app;

        await model.ExportCommand.ExecuteAsync(null);

        var csv = await File.ReadAllTextAsync(Directory.GetFiles(model.ExportFolder).Single());
        StringAssert.Contains(csv, "\"'=Copper Sky - 2019\"");
        Assert.IsFalse(csv.Contains("example.invalid", StringComparison.Ordinal));
        var lines = csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.AreEqual(5, lines.Length);
        Assert.IsTrue(lines.All(line => line.Split("\",\"").Length == lines[0].Split("\",\"").Length), csv);
        Assert.AreEqual("\"Channel\",\"US | Harbor TV\",\"Only in Gamma\",\"\",\"\",\"\",\"\",\"\",\"\",\"US | Harbor TV\",\"News\",\"not stated\",\"\"", lines[1]);
    }

    [TestMethod]
    public async Task ExportList_HasOnlyTheRowsTheFiltersLeave_AndTellsTheWindow()
    {
        var (app, model) = await ComparedAsync(First, Second, Third);
        await using var _ = app;
        model.Result = "Only in Gamma";
        var rows = model.Rows.Count;
        M3UAnalyzer.Application.Exports.ExportNotice? notice = null;
        model.Exported += (_, ended) => notice = ended;

        await model.ExportListCommand.ExecuteAsync(null);

        Assert.IsNotNull(notice?.File);
        StringAssert.StartsWith(Path.GetFileName(notice.File), "comparison-list-");
        var lines = (await File.ReadAllTextAsync(notice.File)).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.IsTrue(rows is > 0 and < 4);
        Assert.AreEqual(rows + 1, lines.Length);
        Assert.IsTrue(lines.Skip(1).All(static line => line.Contains("Only in Gamma", StringComparison.Ordinal)));
        model.SearchText = "nothing has this name";
        Assert.IsFalse(model.ExportListCommand.CanExecute(null));
    }

    [TestMethod]
    public async Task APicker_CannotChangeAFilterWhileItsListIsReplaced()
    {
        var (app, model) = await ComparedAsync(First, Second, Third);
        await using var _ = app;
        model.Result = "Unsure";
        model.PropertyChanged += (_, change) =>
        {
            // What a MAUI picker does when the new list is shorter.
            if (change.PropertyName == nameof(model.Results))
            {
                model.Result = model.Results[^1];
            }
        };
        model.Drill.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(model.Drill.Views) && model.Drill.Views.Count > 0)
            {
                model.Drill.View = model.Drill.Views[^1];
            }
        };

        model.Choices[2].IsChosen = false;
        await model.CompareCommand.ExecuteAsync(null);
        await model.OpenTotalCommand.ExecuteAsync(Total(model, "Channels", "Has").Cells[0]);

        Assert.AreEqual(("All results", 3), (model.Result, model.Rows.Count));
        Assert.AreEqual("Steps", model.Drill.View);
    }

    [TestMethod]
    public async Task AnswerFromBeforeACountryWasReadBetter_StillCounts_AndCanBeForgotten()
    {
        const string one = """
            #EXTM3U
            #EXTINF:-1 group-title="AR | Kids",AR: Orbit Kids
            http://example.invalid/live/u/p/1.ts
            """;
        const string two = """
            #EXTM3U
            #EXTINF:-1 group-title="USA",Harbor TV
            http://example.invalid/live/u/p/2.ts
            """;
        var (app, model) = await ComparedAsync(one, two);
        await using var _ = app;
        Assert.AreEqual(2, model.Rows.Count);

        var ids = model.Choices.ToDictionary(static choice => choice.Source.Name, static choice => choice.Source.Id);
        var queries = app.Services.GetRequiredService<CompareQueries>();
        await queries.SetDecisionAsync(ids["Alpha"], ids["Beta"], "live|AR|orbitkids||", "live|US|harbortv||", true, CancellationToken.None);
        await model.CompareCommand.ExecuteAsync(null);
        Assert.AreEqual((1, 1), (model.Rows.Count, model.AnswerCount));

        model.Selected = model.Rows[0];
        model.SelectedLink = model.Links.Single();
        await model.ForgetCommand.ExecuteAsync(null);
        Assert.AreEqual((2, 0), (model.Rows.Count, model.AnswerCount));
        Assert.AreEqual(0, (await queries.GetDecisionsAsync(ids["Alpha"], ids["Beta"], CancellationToken.None)).Count);
    }

    // "Harbor Uno" is Italian only according to Alpha. "Summit TV" has no country anywhere.
    private const string Mixed = """
        #EXTM3U
        #EXTINF:-1 group-title="ITALY",Harbor Uno HD
        http://example.invalid/live/u/p/1.ts
        #EXTINF:-1 group-title="ITALY",Orbit Due
        http://example.invalid/live/u/p/2.ts
        #EXTINF:-1 group-title="USA | News",Copper News
        http://example.invalid/live/u/p/3.ts
        #EXTINF:-1 group-title="Favourites",Summit TV
        http://example.invalid/live/u/p/4.ts
        #EXTINF:-1 group-title="IT | Movies",Copper Sky (2019)
        http://example.invalid/movie/u/p/5.mp4
        #EXTINF:-1 group-title="Comedy",Quiet Lake (2011)
        http://example.invalid/movie/u/p/6.mp4
        """;

    private const string Plain = """
        #EXTM3U
        #EXTINF:-1 group-title="Favourites",Harbor Uno FHD
        http://example.invalid/live/u/p/1.ts
        #EXTINF:-1 group-title="USA | News",Copper News
        http://example.invalid/live/u/p/3.ts
        #EXTINF:-1 group-title="USA | News",Meadow News
        http://example.invalid/live/u/p/4.ts
        #EXTINF:-1 group-title="Comedy",Quiet Lake (2011)
        http://example.invalid/movie/u/p/6.mp4
        """;

    private static void Pick(TestApp app, params string[] picks) =>
        app.Services.GetRequiredService<InterestStore>().Save(new PickSet(picks.Select(static pick => Analysis.Interests.Pick.Parse(pick) ?? throw new ArgumentException(pick))));

    private static List<int> Numbers(CompareViewModel model) => model.LeftTotals.Concat(model.RightTotals)
        .SelectMany(static row => row.Cells.Where(static cell => cell.IsUsed))
        .SelectMany(static cell => cell.Text.Split(" / "))
        .Select(static text => text == "None labelled" ? 0 : int.Parse(text.Split(' ')[0], System.Globalization.NumberStyles.AllowThousands, System.Globalization.CultureInfo.CurrentCulture))
        .ToList();

    [TestMethod]
    public async Task Scopes_AddUpToEverything()
    {
        var (app, model) = await ComparedAsync(Mixed, Plain);
        await using var _ = app;
        Pick(app, "language:it");

        model.Scope = CompareViewModel.EverythingScope;
        var (all, rows) = (Numbers(model), model.Rows.Count);
        Assert.IsTrue(all.Count > 20 && all.Sum() > 10);
        var (sum, rowSum) = (new int[all.Count], 0);
        foreach (var scope in new[] { CompareViewModel.MineScope, CompareViewModel.OtherScope, CompareViewModel.UnknownScope })
        {
            model.Scope = scope;
            var part = Numbers(model);
            Assert.AreEqual(all.Count, part.Count);
            sum = sum.Zip(part, static (one, other) => one + other).ToArray();
            rowSum += model.Rows.Count;
            Assert.IsTrue(model.Rows.Count > 0, scope);
        }

        CollectionAssert.AreEqual(all, sum);
        Assert.AreEqual(rows, rowSum);
    }

    [TestMethod]
    public async Task ForYou_IsEnoughIfOneSourceSaysSo_AndNumbersOpenTheSameTitles()
    {
        var (app, model) = await ComparedAsync(Mixed, Plain);
        await using var _ = app;
        Pick(app, "language:it");

        Assert.AreEqual((true, CompareViewModel.MineScope), (model.HasPicks, model.Scope));
        CollectionAssert.AreEquivalent(new[] { "Harbor Uno HD", "Orbit Due", "Copper Sky (2019)" }, model.Rows.Select(static row => row.Name).ToArray());
        Assert.AreEqual("2|1", Cells(model, "Channels", "Has"), "Beta has Harbor Uno but does not say that it is Italian");
        Assert.AreEqual("1|None labelled", Cells(model, "Movies", "Has"));
        StringAssert.Contains(model.ScopeNote, "do not label movies");

        foreach (var label in new[] { "Has", "Only here" })
        {
            var cell = Total(model, "Channels", label).Cells[0];
            await model.OpenTotalCommand.ExecuteAsync(cell);
            StringAssert.EndsWith(model.Drill.Path[^1].Title, label == "Has" ? $": {cell.Text}" : "Only in Alpha: 1");
            await model.Drill.CloseAsync();
        }

        await model.OpenTotalCommand.ExecuteAsync(Total(model, "Movies", "Missing here").Cells[1]);
        Assert.AreEqual("Copper Sky (2019)", model.Rows.Single().Name);
        model.Scope = CompareViewModel.OtherScope;
        Assert.IsFalse(model.HasOpened, "the number was counted among other titles");
        CollectionAssert.AreEquivalent(new[] { "Copper News", "Meadow News" }, model.Rows.Select(static row => row.Name).ToArray());
    }

    [TestMethod]
    public async Task ChangedPicks_FilterAgain_AndClearingThemShowsTodaysPage()
    {
        var (app, model) = await ComparedAsync(Mixed, Plain);
        await using var _ = app;
        var (page, numbers) = (Show(model), Numbers(model));
        Assert.AreEqual((false, CompareViewModel.EverythingScope, string.Empty), (model.HasPicks, model.Scope, model.ScopeNote));

        Pick(app, "language:it");
        Assert.AreEqual(3, model.Rows.Count);
        Pick(app, "country:US");
        CollectionAssert.AreEquivalent(new[] { "Copper News", "Meadow News" }, model.Rows.Select(static row => row.Name).ToArray());
        model.Scope = CompareViewModel.OtherScope;
        Pick(app, "country:US", "language:it");
        Assert.AreEqual(CompareViewModel.OtherScope, model.Scope, "a choice is kept while there are picks");

        Pick(app);
        Assert.AreEqual((false, CompareViewModel.EverythingScope, page), (model.HasPicks, model.Scope, Show(model)));
        CollectionAssert.AreEqual(numbers, Numbers(model));
    }

    [TestMethod]
    public async Task ExportList_FollowsTheScope_AndExportAllDoesNot()
    {
        var (app, model) = await ComparedAsync(Mixed, Plain);
        await using var _ = app;
        var all = model.Rows.Count;
        Pick(app, "language:it");

        await model.ExportListCommand.ExecuteAsync(null);
        await model.ExportCommand.ExecuteAsync(null);

        int Lines(string pattern) => File.ReadAllText(Directory.GetFiles(model.ExportFolder, pattern).Single()).Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Length - 1;
        Assert.AreEqual((3, all), (Lines("comparison-list-*"), Lines("comparison-2*")));
    }

    [TestMethod]
    public async Task AnAnswer_KeepsTheScope_AndMayMoveATitle()
    {
        var (app, model) = await ComparedAsync(Mixed, Plain);
        await using var _ = app;
        Pick(app, "language:it");
        model.Selected = model.Rows.Single(static row => row.Name == "Harbor Uno HD");

        await model.RejectCommand.ExecuteAsync(null);

        Assert.AreEqual((CompareViewModel.MineScope, "2|0"), (model.Scope, Cells(model, "Channels", "Has")));
        model.Scope = CompareViewModel.UnknownScope;
        Assert.IsTrue(model.Rows.Any(static row => row.Name == "Harbor Uno FHD"), "on its own, nothing says what it is");
    }

    [TestMethod]
    public async Task TitlesOfAKindOnlyOneSourceKnows_AreJudgedAlone()
    {
        var (app, model) = await ComparedAsync(Mixed, Plain);
        await using var _ = app;
        var whole = await app.Services.GetRequiredService<ComparisonService>().CompareAsync(model.Choices.Select(static choice => choice.Source).ToList(), null, CancellationToken.None);
        var comparison = whole with
        {
            Sides = [whole.Sides[0], whole.Sides[1] with { Imported = new HashSet<CatalogSection> { CatalogSection.Live } }],
            Rows = whole.Rows.Where(static row => row.Row.Kind != WorkKind.Movie).ToList(),
        };
        var picks = new PickSet([Analysis.Interests.Pick.Parse("language:it")!]);

        string Movies(Interest interest) => string.Join(',', comparison.Only(picks, interest).Works(0).Where(static work => work.Kind == WorkKind.Movie).Select(static work => work.Name));
        Assert.AreEqual(("Copper Sky (2019)", "", "Quiet Lake (2011)"), (Movies(Interest.Mine), Movies(Interest.Other), Movies(Interest.Unknown)));
        Assert.IsNull(comparison.Only(picks, Interest.Mine).Totals(0, WorkKind.Movie), "still nothing to compare them with");
    }
}
