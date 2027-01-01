using M3UAnalyzer.Application.Tests.TestSupport;
using M3UAnalyzer.Application.ViewModels;
using M3UAnalyzer.Domain.Sources;
using Microsoft.Extensions.DependencyInjection;

namespace M3UAnalyzer.Application.Tests.ViewModels;

[TestClass]
public sealed class CompareMissingSectionTests
{
    private static SourceConnection Panel(string name, bool movies = true) =>
        SourceConnection.ForXtream(name, "http://example.invalid:8080", "alice", "s3cret", includeVod: movies);

    private static async Task<CompareViewModel> CompareAsync(TestApp app)
    {
        var model = app.Services.GetRequiredService<CompareViewModel>();
        await model.RefreshAsync();
        await model.CompareCommand.ExecuteAsync(null);
        return model;
    }

    /// <summary>"has, only here, missing, unsure" of the first source, then of the second.</summary>
    private static string Row(CompareViewModel model, string label)
    {
        var rows = model.LeftTotals.Concat(model.RightTotals).SkipWhile(row => !row.IsHeading || row.Label != label).Skip(1).Take(4).ToList();
        return string.Join('|', Enumerable.Range(0, 2).Select(side => string.Join(',', rows.Select(row => row.Cells[side].Text))));
    }

    [TestMethod]
    public async Task BothComplete_CompareEverything()
    {
        await using var app = await TestApp.StartAsync();
        await app.ImportAsync(Panel("Alpha"));
        await app.ImportAsync(Panel("Beta"));

        var model = await CompareAsync(app);

        Assert.AreEqual("2,0,0,0|2,0,0,0", Row(model, "Movies"));
        Assert.IsFalse(model.Status.Contains("not compared", StringComparison.Ordinal), model.Status);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task SkippedMovies_AreUnknown_NotMissing(bool firstLacksThem)
    {
        await using var app = await TestApp.StartAsync();
        await app.ImportAsync(Panel("Alpha", movies: !firstLacksThem));
        await app.ImportAsync(Panel("Beta", movies: firstLacksThem));

        var model = await CompareAsync(app);

        Assert.AreEqual("Unknown,Unknown,Unknown,Unknown|Unknown,Unknown,Unknown,Unknown", Row(model, "Movies"));
        Assert.IsFalse(model.Rows.Any(static row => row.Kind == "Movie"));
        Assert.AreEqual("1,0,0,0|1,0,0,0", Row(model, "Series"));
        StringAssert.Contains(model.Status, $"Movies not compared: not imported from {(firstLacksThem ? "Alpha" : "Beta")}.");
        var fact = model.RightTotals.Single(static row => row.Label == "Advertised as 4K");
        Assert.AreEqual("Unknown", fact.Cells[firstLacksThem ? 0 : 1].Text);
        Assert.AreNotEqual("Unknown", fact.Cells[firstLacksThem ? 1 : 0].Text);
    }

    [TestMethod]
    public async Task FailedSection_IsUnknown()
    {
        await using var app = await TestApp.StartAsync();
        await app.ImportAsync(Panel("Alpha"));
        app.Provider.Overrides["xtream/series.json"] = "not json";
        await app.ImportAsync(Panel("Beta"));

        var model = await CompareAsync(app);

        Assert.AreEqual("Unknown,Unknown,Unknown,Unknown|Unknown,Unknown,Unknown,Unknown", Row(model, "Series"));
        StringAssert.Contains(model.Status, "Series not compared: not imported from Beta.");
    }

    [TestMethod]
    public async Task ImportedButEmpty_IsNotUnknown()
    {
        await using var app = await TestApp.StartAsync();
        await app.ImportAsync(Panel("Alpha"));
        app.Provider.Overrides["xtream/series.json"] = "[]";
        await app.ImportAsync(Panel("Beta"));

        Assert.AreEqual("1,1,0,0|0,0,1,0", Row(await CompareAsync(app), "Series"));
    }

    [TestMethod]
    public async Task OneOfThreeWithoutMovies_DoesNotHideTheOthers()
    {
        await using var app = await TestApp.StartAsync();
        await app.ImportAsync(Panel("Alpha"));
        await app.ImportAsync(Panel("Beta", movies: false));
        await app.ImportAsync(Panel("Gamma"));

        var model = await CompareAsync(app);

        var has = model.RightTotals.SkipWhile(static row => row.Label != "Movies").Skip(1).First();
        CollectionAssert.AreEqual(new[] { "2", "Unknown", "2", "" }, has.Cells.Select(static cell => cell.Text).ToArray());
        StringAssert.Contains(model.Status, "Movies compared without Beta: not imported.");
        var movie = model.Rows.First(static row => row.Kind == "Movie");
        Assert.AreEqual(("In all that are known", "?"), (movie.Result, movie.Cells[1].Text));
        model.Result = "Missing from Beta";
        Assert.IsFalse(model.Rows.Any(static row => row.Kind == "Movie"));
        await model.ExportCommand.ExecuteAsync(null);
        StringAssert.Contains(await File.ReadAllTextAsync(Directory.GetFiles(model.ExportFolder).Single()), "\"unknown\",\"unknown\",\"unknown\"");
    }
}
