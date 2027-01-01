using M3UAnalyzer.Application.Tests.TestSupport;
using M3UAnalyzer.Application.ViewModels;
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

    private static async Task<(TestApp App, CompareViewModel Model)> ComparedAsync()
    {
        var app = await TestApp.StartAsync();
        foreach (var (name, text) in new[] { ("Alpha", First), ("Beta", Second) })
        {
            var file = Path.Combine(app.Paths.DataDirectory, name + ".m3u");
            await File.WriteAllTextAsync(file, text);
            await app.ImportAsync(SourceConnection.ForPlaylistFile(name, file));
        }

        var model = app.Services.GetRequiredService<CompareViewModel>();
        await model.RefreshAsync();
        await model.CompareCommand.ExecuteAsync(null);
        return (app, model);
    }

    [TestMethod]
    public async Task Compare_SummarisesAndExplains()
    {
        var (app, model) = await ComparedAsync();
        await using var _ = app;

        var channels = model.Summary.Single(static r => r.Label == "Channels");
        Assert.AreEqual(("1", "1"), (channels.Same, channels.Unsure));
        Assert.AreEqual("1", model.Summary.Single(static r => r.Label == "Movies").OtherQuality);
        Assert.AreEqual(3, model.Matches.Count);
        Assert.AreEqual(("0 / 0 / 1 / 0", "1"), (model.Facts[0].A, model.Facts[1].B));
    }

    [TestMethod]
    public async Task Answers_AreRememberedAndCanBeForgotten()
    {
        var (app, model) = await ComparedAsync();
        await using var _ = app;

        model.Selected = model.Matches.Single(static r => r.Result == "Unsure");
        await model.ConfirmCommand.ExecuteAsync(null);
        await model.CompareCommand.ExecuteAsync(null);
        model.Selected = model.Matches.Single(static r => r.Result == "Same (yours)" && r.NameA.Contains("Summit", StringComparison.Ordinal));
        await model.ForgetCommand.ExecuteAsync(null);
        model.Selected = model.Matches.Single(static r => r.Result == "Unsure");
        await model.RejectCommand.ExecuteAsync(null);

        Assert.AreEqual(4, model.Matches.Count, "the rejected pair is now two rows");
        await model.ClearAnswersCommand.ExecuteAsync(null);
        Assert.AreEqual(3, model.Matches.Count);
    }

    [TestMethod]
    public async Task Export_HasNoAddresses_AndNoFormulas()
    {
        var (app, model) = await ComparedAsync();
        await using var _ = app;

        await model.ExportCommand.ExecuteAsync(null);

        var csv = await File.ReadAllTextAsync(Directory.GetFiles(model.ExportFolder).Single());
        StringAssert.Contains(csv, "\"'=Copper Sky - 2019\"");
        Assert.IsFalse(csv.Contains("example.invalid", StringComparison.Ordinal));
    }
}
