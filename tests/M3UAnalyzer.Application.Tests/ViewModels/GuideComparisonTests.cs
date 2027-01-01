using M3UAnalyzer.Application.Tests.TestSupport;
using M3UAnalyzer.Application.ViewModels;
using M3UAnalyzer.Domain.Sources;
using Microsoft.Extensions.DependencyInjection;

namespace M3UAnalyzer.Application.Tests.ViewModels;

[TestClass]
public sealed class GuideComparisonTests
{
    private static readonly DateTime Now = DateTime.UtcNow;

    private static string Time(double hours) => Now.AddHours(hours).ToString("yyyyMMddHHmmss", System.Globalization.CultureInfo.InvariantCulture) + " +0000";

    /// <summary>A guide channel with two-hour programmes until the hour given.</summary>
    private static string Channel(string name, int until, double later = 0) => $"<channel id=\"{name}\"><display-name>{name}</display-name></channel>"
        + string.Concat(Enumerable.Range(-7, 40).Where(i => (i * 2) + 2 <= until)
            .Select(i => $"<programme start=\"{Time((i * 2) + later)}\" stop=\"{Time((i * 2) + 2 + later)}\" channel=\"{name}\"><title>{name} show {i}</title></programme>"));

    private static async Task ImportAsync(TestApp app, string name, string channels, string? guide)
    {
        var file = Path.Combine(app.Paths.DataDirectory, name + ".m3u");
        await File.WriteAllTextAsync(file, "#EXTM3U\n" + string.Concat(channels.Split(',').Select(static (channel, i) => $"#EXTINF:-1 group-title=\"News\",{channel}\nhttp://example.invalid/live/u/p/{i}.ts\n")));
        var connection = SourceConnection.ForPlaylistFile(name, file);
        if (guide is not null)
        {
            app.Provider.Overrides["xmltv/guide-small.xml"] = $"<tv>{guide}</tv>";
            connection = connection.WithGuide("http://example.invalid/xmltv", null);
        }

        await app.ImportAsync(connection);
    }

    private static async Task<CompareViewModel> CompareAsync(TestApp app)
    {
        var model = app.Services.GetRequiredService<CompareViewModel>();
        await model.RefreshAsync();
        await model.CompareCommand.ExecuteAsync(null);
        model.TotalsView = CompareViewModel.GuidesView;
        return model;
    }

    private static string Cells(CompareViewModel model, string label) => string.Join('|', model.LeftTotals.Concat(model.RightTotals).First(row => row.Label == label).Cells.Where(static cell => cell.IsUsed).Select(static cell => cell.Text));

    [TestMethod]
    public async Task SharedChannels_AreRated_AndEveryNumberOpensItsRows()
    {
        await using var app = await TestApp.StartAsync();
        await ImportAsync(app, "Alpha", "Orbit News,Summit TV,Harbor TV,Lake TV", Channel("Orbit News", 40) + Channel("Summit TV", 40) + Channel("Lake TV", 40));
        await ImportAsync(app, "Beta", "Orbit News,Summit TV,Harbor TV", Channel("Orbit News", 40, later: 5) + Channel("Summit TV", 10));

        var model = await CompareAsync(app);

        Assert.AreEqual("3 shared channels", model.LeftTotals[0].Label);
        Assert.AreEqual("2 (66.7%)|1 (33.3%)", Cells(model, "Full guide"));
        Assert.AreEqual("0 (0.0%)|1 (33.3%)", Cells(model, "Partial guide"));
        Assert.AreEqual("1 (33.3%)|1 (33.3%)", Cells(model, "No listings"));
        Assert.AreEqual(("1|0", "1|0", "1|0"), (Cells(model, "Better guide"), Cells(model, "Only here"), Cells(model, "Only here, full guide")));
        StringAssert.Contains(model.GuideNotes, "none has a guide: 1");
        StringAssert.Contains(model.GuideNotes, "shifted on 1 (1 of them: Beta looks 5 hours later)");

        await model.OpenTotalCommand.ExecuteAsync(model.RightTotals.Single(static row => row.Label == "Better guide").Cells[0]);
        Assert.AreEqual(("Alpha: better guide", "Summit TV"), (model.OpenedText, model.Rows.Single().Name));
        CollectionAssert.AreEqual(new[] { "Yes · Full guide", "Yes · Partial guide" }, model.Rows[0].Cells.Take(2).Select(static cell => cell.Text).ToArray());
        await model.ShowAllCommand.ExecuteAsync(null);

        foreach (var (filter, rows) in new[] { ("Alpha better", 1), ("Beta better", 0), ("Equal guides", 1), ("None has a guide", 1), ("Cannot compare", 0), ("Listings shifted", 1), ("Listings differ", 0) })
        {
            model.GuideResult = filter;
            Assert.AreEqual(rows, model.Rows.Count, filter);
        }

        model.GuideResult = "Listings shifted";
        model.Selected = model.Rows.Single();
        StringAssert.Contains(model.Detail.Single(static line => line.Label == "Guide").Value, "Beta's listings look 5 hours later than Alpha's.");
    }

    [TestMethod]
    public async Task MissingGuide_IsUnknown_NeverZero()
    {
        await using var app = await TestApp.StartAsync();
        await ImportAsync(app, "Alpha", "Orbit News", Channel("Orbit News", 40));
        await ImportAsync(app, "Beta", "Orbit News", null);

        var model = await CompareAsync(app);

        Assert.AreEqual(("1 (100.0%)|Unknown", "0|Unknown"), (Cells(model, "Full guide"), Cells(model, "Better guide")));
        StringAssert.Contains(model.GuideNotes, "Beta: guide unknown, it was not read.");
        model.GuideResult = "Cannot compare";
        Assert.AreEqual(1, model.Rows.Count);
    }

    [TestMethod]
    public async Task NoGuideAtAll_SaysWhatToDo()
    {
        await using var app = await TestApp.StartAsync();
        await ImportAsync(app, "Alpha", "Orbit News", null);
        await ImportAsync(app, "Beta", "Orbit News", null);

        var model = await CompareAsync(app);

        Assert.AreEqual(0, model.LeftTotals.Count);
        StringAssert.StartsWith(model.GuideNotes, "No guide was read for these sources.");
    }

    [TestMethod]
    public async Task Export_HasTheGuideResult_AndNoAddress()
    {
        await using var app = await TestApp.StartAsync();
        await ImportAsync(app, "Alpha", "Orbit News", Channel("Orbit News", 40));
        await ImportAsync(app, "Beta", "Orbit News", Channel("Orbit News", 10));
        var model = await CompareAsync(app);

        await model.ExportCommand.ExecuteAsync(null);

        var csv = await File.ReadAllTextAsync(Directory.GetFiles(model.ExportFolder).Single());
        StringAssert.Contains(csv, "\"Full guide\",\"Same name\",\"\",\"40 hours ahead\"");
        StringAssert.Contains(csv, "\"Alpha has the better guide\"");
        Assert.IsFalse(csv.Contains("example.invalid", StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task BrowseDetail_ShowsTheGuideOfAnEntry()
    {
        await using var app = await TestApp.StartAsync();
        await ImportAsync(app, "Alpha", "Orbit News,Harbor TV", Channel("Orbit News", 10));
        await ImportAsync(app, "Beta", "Orbit News", null);
        var browse = app.Services.GetRequiredService<BrowseViewModel>();
        await browse.RefreshAsync();

        async Task<string> Lines(int item)
        {
            var shown = new TaskCompletionSource();
            void Added(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs change)
            {
                // The last line of every entry.
                if (change.NewItems?[0] is DetailLine { Label: "Compared as" })
                {
                    shown.TrySetResult();
                }
            }

            browse.Detail.CollectionChanged += Added;
            browse.SelectedItem = browse.Items[item];
            await shown.Task.WaitAsync(TimeSpan.FromSeconds(10));
            browse.Detail.CollectionChanged -= Added;

            return string.Join('\n', browse.Detail.Where(static line => line.Label.Contains("uide", StringComparison.Ordinal)).Select(static line => $"{line.Label}: {line.Value}").Distinct());
        }

        var known = await Lines(0);
        StringAssert.Contains(known, "Guide channel: Orbit News\nGuide matched by: Same name\nGuide rating: Partial guide (24 hours after the guide was read)");
        StringAssert.Contains(known, "Longest gap in the guide: 14 hours");
        Assert.AreEqual("Guide: No guide channel was found for this entry.", await Lines(1));

        await browse.SelectSourceAsync(browse.Sources.Single(static source => source.Name == "Beta"));
        Assert.AreEqual("Guide: Unknown. This source's guide was not read.", await Lines(0));
    }
}
