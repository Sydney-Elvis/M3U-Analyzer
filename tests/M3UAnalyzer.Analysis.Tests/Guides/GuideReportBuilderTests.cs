using M3UAnalyzer.Analysis.Reports;
using M3UAnalyzer.Domain.Epg;

namespace M3UAnalyzer.Analysis.Tests.Guides;

[TestClass]
public sealed class GuideReportBuilderTests
{
    private static readonly DateTimeOffset Read = new(2026, 10, 15, 10, 0, 0, TimeSpan.Zero);

    private static GuideChannelData Channel(string name, params GuideProgramme[] programmes) => new(name, name, true, programmes);

    private static GuideProgramme Programme(int from, int to) => new(Read.AddHours(from), Read.AddHours(to), 7, false);

    [TestMethod]
    public void EntriesAreCountedOnce_AndHeadingsNotAtAll()
    {
        var channels = new Dictionary<long, GuideChannelData>
        {
            [1] = Channel("Full", Programme(0, 72)),
            [2] = Channel("Empty"),
            [3] = Channel("Old", Programme(-3, -2)),
        };
        var links = new Dictionary<long, GuideReportLink> { [10] = new(1, false), [11] = new(1, false), [12] = new(2, false), [13] = new(3, false), [14] = new(1, true) };
        var entries = new[] { (10, "Orbit News HD"), (11, "Orbit News 4K"), (12, "Summit TV"), (13, "Harbor TV"), (14, "Lake TV"), (15, "Forest TV"), (16, "##### NEWS #####") }
            .Select(static entry => new GuideReportEntry(entry.Item1, entry.Item2, "News")).ToList();

        var cards = GuideReportBuilder.Build(Read, channels, links, entries).ToDictionary(static card => card.Key, static card => card.Value);

        Assert.AreEqual("2 (33.3%)", cards["guide-full"].Text);
        Assert.AreEqual("0 (0.0%)", cards["guide-partial"].Text);
        Assert.AreEqual("1 (16.7%)", cards["guide-old"].Text);
        Assert.AreEqual("1 (16.7%)", cards["guide-unclear"].Text);
        Assert.AreEqual(("2 (33.3%)", "1 without a guide channel, 1 with an empty one\nSummit TV\nForest TV"), (cards["guide-none"].Text, cards["guide-none"].Detail));
        Assert.AreEqual("3 days ahead", cards["guide-reach"].Text);
    }

    [TestMethod]
    public void Unknown_HasTheSameRows()
    {
        var known = GuideReportBuilder.Build(Read, new Dictionary<long, GuideChannelData>(), new Dictionary<long, GuideReportLink>(), []);
        var unknown = GuideReportBuilder.Unknown("because");

        CollectionAssert.AreEqual(known.Select(static card => card.Key).ToArray(), unknown.Select(static card => card.Key).ToArray());
        Assert.IsTrue(unknown.All(static card => card.Value is { Text: "Unknown", Detail: "because" }));
    }
}
