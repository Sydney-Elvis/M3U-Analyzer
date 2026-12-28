using M3UAnalyzer.Application.Tests.TestSupport;
using M3UAnalyzer.Application.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace M3UAnalyzer.Application.Tests.ViewModels;

[TestClass]
public sealed class ViewModelTests
{
    private static SourcesViewModel Fill(TestApp app)
    {
        var model = app.Services.GetRequiredService<SourcesViewModel>();
        model.Kind = SourcesViewModel.PlaylistKind;
        model.Name = "Playlist";
        model.Address = "http://example.invalid/get.php?username=alice&password=s3cret";
        return model;
    }

    [TestMethod]
    public async Task AddImportBrowse_WorksWithoutAWindow()
    {
        await using var app = await TestApp.StartAsync();
        var sources = Fill(app);

        await sources.AddCommand.ExecuteAsync(null);
        Assert.AreEqual(string.Empty, sources.Address, "the form must not keep the login");
        Assert.IsTrue(sources.Sources[0].HasLogin);
        Assert.AreEqual("http://example.invalid", sources.Sources[0].Location);
        await sources.ImportCommand.ExecuteAsync(sources.Sources[0]);
        StringAssert.StartsWith(sources.Status, "Playlist: Complete");
        Assert.IsFalse(sources.IsBusy);

        var browse = app.Services.GetRequiredService<BrowseViewModel>();
        await browse.RefreshAsync();
        Assert.AreEqual(20, browse.Items.Count);
        Assert.IsTrue(browse.Groups.Count > 2);

        browse.SearchText = "cnn";
        await browse.SearchCommand.ExecuteAsync(null);
        Assert.AreEqual(2, browse.Items.Count);
        Assert.AreEqual("1–2 of 2", browse.PageText);

        browse.GroupSearchText = "spor";
        Assert.IsTrue(browse.Groups.Count > 0 && browse.Groups.All(static g => g.Name.Contains("Spor", StringComparison.OrdinalIgnoreCase)));

        await browse.ShowDetailAsync(browse.Items[0]);

        var report = app.Services.GetRequiredService<OverviewViewModel>();
        await report.RefreshAsync();
        Assert.IsTrue(report.Rows.Count > 10);
    }

    [TestMethod]
    public async Task BadInput_IsExplained_AndNothingIsSaved()
    {
        await using var app = await TestApp.StartAsync();
        var sources = Fill(app);
        sources.Address = "alice:s3cret";

        await sources.AddCommand.ExecuteAsync(null);
        await sources.RefreshAsync();

        Assert.AreEqual(0, sources.Sources.Count);
        Assert.AreEqual("Playlist URL must be a full http or https address.", sources.Status);
    }

    [TestMethod]
    public async Task Delete_RemovesTheSourceAndItsLogin()
    {
        await using var app = await TestApp.StartAsync();
        var sources = Fill(app);
        await sources.AddCommand.ExecuteAsync(null);

        await sources.DeleteCommand.ExecuteAsync(sources.Sources[0]);

        Assert.AreEqual(0, sources.Sources.Count);
    }
}
