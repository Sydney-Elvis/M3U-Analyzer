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

    private static string Row(CompareViewModel model, string label)
    {
        var row = model.Summary.Single(row => row.Label == label);
        return string.Join('|', row.Same, row.OtherQuality, row.Unsure, row.OnlyA, row.OnlyB);
    }

    [TestMethod]
    public async Task BothComplete_CompareEverything()
    {
        await using var app = await TestApp.StartAsync();
        await app.ImportAsync(Panel("Alpha"));
        await app.ImportAsync(Panel("Beta"));

        var model = await CompareAsync(app);

        Assert.AreEqual("2|0|0|0|0", Row(model, "Movies"));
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

        Assert.AreEqual("Unknown|Unknown|Unknown|Unknown|Unknown", Row(model, "Movies"));
        Assert.IsFalse(model.Matches.Any(static row => row.Kind == "Movie"));
        Assert.AreEqual("1|0|0|0|0", Row(model, "Series"));
        StringAssert.Contains(model.Status, $"Movies not compared: not imported from {(firstLacksThem ? "Alpha" : "Beta")}.");
        var fact = model.Facts.Single(static fact => fact.Label == "Movies advertised as 4K");
        Assert.AreEqual("Unknown", firstLacksThem ? fact.A : fact.B);
        Assert.AreNotEqual("Unknown", firstLacksThem ? fact.B : fact.A);
    }

    [TestMethod]
    public async Task FailedSection_IsUnknown()
    {
        await using var app = await TestApp.StartAsync();
        await app.ImportAsync(Panel("Alpha"));
        app.Provider.Overrides["xtream/series.json"] = "not json";
        await app.ImportAsync(Panel("Beta"));

        var model = await CompareAsync(app);

        Assert.AreEqual("Unknown|Unknown|Unknown|Unknown|Unknown", Row(model, "Series"));
        StringAssert.Contains(model.Status, "Series not compared: not imported from Beta.");
    }

    [TestMethod]
    public async Task ImportedButEmpty_IsNotUnknown()
    {
        await using var app = await TestApp.StartAsync();
        await app.ImportAsync(Panel("Alpha"));
        app.Provider.Overrides["xtream/series.json"] = "[]";
        await app.ImportAsync(Panel("Beta"));

        Assert.AreEqual("0|0|0|1|0", Row(await CompareAsync(app), "Series"));
    }
}
