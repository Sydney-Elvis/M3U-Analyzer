using M3UAnalyzer.Application.Exports;
using M3UAnalyzer.Application.Tests.TestSupport;
using M3UAnalyzer.Application.ViewModels;
using M3UAnalyzer.Domain.Sources;
using Microsoft.Extensions.DependencyInjection;

namespace M3UAnalyzer.Application.Tests.ViewModels;

[TestClass]
public sealed class CatalogExportTests
{
    private const string Playlist = """
        #EXTM3U
        #EXTINF:-1 tvg-id="o.us" tvg-country="US" group-title="US | News",##### NEWS #####
        http://example.invalid/live/secretuser/secretpass/1.ts
        #EXTINF:-1 tvg-id="o.us" tvg-country="US" group-title="US | News",US | Orbit News HD
        http://example.invalid/live/secretuser/secretpass/2.ts
        #EXTINF:-1 group-title="US | News",US | Orbit News 4K
        http://example.invalid/live/secretuser/secretpass/3.ts
        #EXTINF:-1 group-title="Mixed",US | Orbit News FHD
        http://example.invalid/live/secretuser/secretpass/4.ts
        #EXTINF:-1 group-title="Mixed",=Copper Sky (2019)
        http://example.invalid/movie/secretuser/secretpass/5.mp4
        #EXTINF:-1 group-title="Shows",Lake House S01E01
        http://example.invalid/series/secretuser/secretpass/6.mp4
        #EXTINF:-1,US | Harbor TV
        http://example.invalid/live/secretuser/secretpass/7.ts

        """;

    private static async Task<(TestApp App, BrowseViewModel Model)> StartAsync()
    {
        var app = await TestApp.StartAsync();
        var file = Path.Combine(app.Paths.DataDirectory, "a.m3u");
        await File.WriteAllTextAsync(file, Playlist);
        await app.ImportAsync(SourceConnection.ForPlaylistFile("Alpha / one", file));
        var model = app.Services.GetRequiredService<BrowseViewModel>();
        await model.RefreshAsync();
        return (app, model);
    }

    /// <summary>Each line as column name to value.</summary>
    private static List<Dictionary<string, string>> Read(string file)
    {
        var lines = File.ReadAllLines(file).Select(static line => line.Trim('\uFEFF')[1..^1].Split("\",\"")).ToList();
        Assert.IsTrue(lines.All(line => line.Length == lines[0].Length));
        return lines.Skip(1).Select(line => lines[0].Zip(line).ToDictionary(static cell => cell.First, static cell => cell.Second)).ToList();
    }

    [TestMethod]
    public async Task Export_WritesEveryGroupAndEntry_WhateverTheFiltersShow()
    {
        var (app, model) = await StartAsync();
        await using var _ = app;
        model.Type = "Movies";
        ExportNotice? notice = null;
        model.Exported += (_, ended) => notice = ended;

        await model.ExportCommand.ExecuteAsync(null);

        Assert.IsNotNull(notice?.File);
        StringAssert.Contains(notice.Message, "4 groups and 7 entries");
        StringAssert.StartsWith(Path.GetFileName(notice.File), "Alpha---one-groups-");
        var groups = Read(notice.File);
        CollectionAssert.AreEqual(
            new[] { "Live|US | News|3", "Live|Mixed|1", "Movie|Mixed|1", "Series|Shows|1", "Live|(no group)|1" },
            groups.Select(static row => $"{row["Type"]}|{row["Group"]}|{row["Entries"]}").ToArray());
        var news = groups[0];
        Assert.AreEqual(("1", "1", "0", "1"), (news["Headings"], news["Different titles"], news["Titles only in this group"], news["Repeats in this group"]));
        Assert.AreEqual(("1", "1", "US 2", "Unknown"), (news["UHD"], news["HD"], news["Countries"], news["With guide channel"]));
        Assert.AreEqual(("##### NEWS #####", "US | Orbit News HD; US | Orbit News 4K"), (news["Heading names"], news["Sample names"]));
        Assert.AreEqual(("Movie", "Live"), (groups[1]["Same group name also used for"], groups[2]["Same group name also used for"]));
        Assert.AreEqual(("2019", "2019"), (groups[2]["First year"], groups[2]["Last year"]));

        var entries = Read(Directory.GetFiles(model.ExportFolder, "*-entries-*").Single());
        Assert.AreEqual(7, entries.Count);
        CollectionAssert.AreEqual(
            new[] { "Heading", "Title", "Copy of a title", "Copy of a title", "Title", "Title", "Title" },
            entries.Select(static row => row["Counted as"]).ToArray());
        Assert.AreEqual(("##### NEWS #####", "HD", "tvg-country=US"), (entries[1]["Under heading"], entries[1]["Quality"], entries[1]["Other attributes"]));
        Assert.AreEqual(("'=Copper Sky (2019)", "Movie"), (entries[5]["Name"], entries[5]["Type"]));
        Assert.AreEqual(("Regular", "US", "English"), (entries[1]["Kind of content"], entries[1]["Place"], entries[1]["Language"]));
        Assert.AreEqual(("Regular", "", ""), (entries[5]["Kind of content"], entries[5]["Place"], entries[5]["Language"]));
    }

    [TestMethod]
    public async Task Export_HasNoAddressAndNoLogin()
    {
        var (app, model) = await StartAsync();
        await using var _ = app;

        await model.ExportCommand.ExecuteAsync(null);

        foreach (var file in Directory.GetFiles(model.ExportFolder))
        {
            var text = await File.ReadAllTextAsync(file);
            Assert.IsFalse(text.Contains("example.invalid", StringComparison.Ordinal) || text.Contains("secret", StringComparison.Ordinal), file);
        }
    }

    [TestMethod]
    public async Task ExportThatCannotBeWritten_SaysSo()
    {
        var (app, model) = await StartAsync();
        await using var _ = app;
        model.ExportFolder = Path.Combine(app.Paths.DataDirectory, "a.m3u");
        ExportNotice? notice = null;
        model.Exported += (_, ended) => notice = ended;

        await model.ExportCommand.ExecuteAsync(null);

        Assert.AreEqual(("Export failed", null), (notice?.Title, notice?.File));
        Assert.IsTrue(model.ExportCommand.CanExecute(null));
    }
}
