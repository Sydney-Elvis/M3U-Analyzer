using M3UAnalyzer.Analysis.Guides;
using M3UAnalyzer.Analysis.Matching;
using M3UAnalyzer.Domain.Catalog;
using M3UAnalyzer.Domain.Epg;

namespace M3UAnalyzer.Analysis.Tests.Guides;

[TestClass]
public sealed class GuideComparerTests
{
    private static readonly DateTimeOffset At = new(2026, 10, 15, 10, 0, 0, TimeSpan.Zero);

    /// <summary>One copy of a channel: its name, and how many hours of guide it has. Null means no guide channel, a tilde an unclear link.</summary>
    private static GuideSide Side(DateTimeOffset read, params (string Name, string? Guide)[] copies)
    {
        var items = copies.Select(static (copy, i) => new MatchInput(i, ContentType.Live, copy.Name, null, null)).ToList();
        var channels = new Dictionary<long, GuideChannelData>();
        var links = new Dictionary<long, GuideCopyLink>();
        foreach (var (copy, i) in copies.Select(static (copy, i) => (copy, i)))
        {
            if (copy.Guide is not { } guide)
            {
                continue;
            }

            var hours = double.Parse(guide.TrimStart('~', '!'), System.Globalization.CultureInfo.InvariantCulture);
            var title = guide.StartsWith('!') ? TitleFingerprint.Of("No Game Today") : TitleFingerprint.Of("Show");
            channels[i] = new GuideChannelData($"id{i}", $"Guide {i}", true, hours == 0 ? [] : [new GuideProgramme(At.AddHours(-3), At.AddHours(hours), title, false)]);
            links[i] = new GuideCopyLink(i, GuideLinkRule.GuideId, guide.StartsWith('~'));
        }

        return new GuideSide(WorkBuilder.Build(items), new SourceGuide(read, 1, channels, links));
    }

    private static GuideSide Side(params (string Name, string? Guide)[] copies) => Side(At, copies);

    private static GuideSide WithoutGuide(string name) => new(WorkBuilder.Build([new MatchInput(1, ContentType.Live, name, null, null)]), null);

    private static GuideComparison Compare(params GuideSide[] sides)
    {
        var rows = TitleRows.Build(sides.Select(static (side, i) => new RowSource($"s{i}", side.Works.Works)).ToList());
        return GuideComparer.Compare(sides, rows) ?? throw new AssertFailedException("no guide at all");
    }

    private static string Result(params GuideSide[] sides)
    {
        var row = Compare(sides).Rows.Single() ?? throw new AssertFailedException("not a channel");
        return $"{row.Verdict} {string.Join(',', row.Best)}".Trim();
    }

    [TestMethod]
    [DataRow("24", "24", "Equal 0,1")]
    [DataRow("24", "23", "Better 0", DisplayName = "full beats partial")]
    [DataRow("4", "12", "Better 1", DisplayName = "much more of the window")]
    [DataRow("10", "11.9", "Equal 0,1", DisplayName = "less than two hours apart")]
    [DataRow("10", "12", "Better 1", DisplayName = "exactly two hours apart")]
    [DataRow("3", "!24", "Better 0", DisplayName = "partial beats filler")]
    [DataRow("-1", "0", "Neither", DisplayName = "out of date and empty")]
    [DataRow(null, "24", "Better 1", DisplayName = "no guide channel")]
    [DataRow("~24", "24", "CannotCompare", DisplayName = "an unclear link never counts")]
    public void TwoSources(string? first, string? second, string expected) =>
        Assert.AreEqual(expected, Result(Side(("US | Orbit", first)), Side(("US | Orbit", second))));

    [TestMethod]
    public void UnknownGuide_IsNotAWorseGuide()
    {
        Assert.AreEqual("CannotCompare", Result(Side(("US | Orbit", "24")), WithoutGuide("US | Orbit")));
        Assert.AreEqual("Better 2", Result(Side(("US | Orbit", "5")), WithoutGuide("US | Orbit"), Side(("US | Orbit", "24"))));
        Assert.IsNull(GuideComparer.Compare([WithoutGuide("US | Orbit")], []));
    }

    [TestMethod]
    [DataRow("24", "24", "5", "Shared 0,1")]
    [DataRow("24", "24", "24", "Equal 0,1,2")]
    [DataRow("5", "24", "!24", "Better 1")]
    [DataRow("10", "11.5", "13", "Shared 1,2", DisplayName = "close to the best is as good")]
    public void ThreeSources(string first, string second, string third, string expected) =>
        Assert.AreEqual(expected, Result(Side(("US | Orbit", first)), Side(("US | Orbit", second)), Side(("US | Orbit", third))));

    [TestMethod]
    public void TheBestCopy_SpeaksForTheChannel()
    {
        var side = Side(("US | Orbit HD", null), ("US | Orbit 4K", "24"), ("US | Orbit", "5"), ("US | Orbit SD", "~24"));

        var cell = Compare(side, Side(("US | Orbit", "24"))).Rows.Single()?.Cells[0];

        Assert.AreEqual((GuideRating.Full, 1L, 4, 2), (cell?.Rating?.Rating, cell?.Channel, cell?.Copies, cell?.CopiesWithGuide));
    }

    [TestMethod]
    public void UnclearCopy_BesideAnEmptyOne_IsUnclear()
    {
        var cell = Compare(Side(("US | Orbit HD", "0"), ("US | Orbit", "~24")), Side(("US | Orbit", "24"))).Rows.Single()?.Cells[0];

        Assert.IsTrue(cell?.IsApproximate);
    }

    [TestMethod]
    public void EveryGuide_IsRatedFromTheLatestDownload()
    {
        var comparison = Compare(Side(At.AddHours(-20), ("US | Orbit", "1")), Side(At.AddHours(2), ("US | Orbit", "30")));

        Assert.AreEqual(At.AddHours(2), comparison.AtUtc);
        Assert.AreEqual(GuideRating.OutOfDate, comparison.Rows.Single()?.Cells[0]?.Rating?.Rating);
    }

    [TestMethod]
    public void OtherRows_AreNotCompared()
    {
        var rows = Compare(Side(("US | Orbit", "24"), ("US | Summit", "24")), Side(("US | Summit (East)", "24"))).Rows;

        CollectionAssert.AreEquivalent(new[] { GuideVerdict.OnlyOneSource, GuideVerdict.UnsureMatch }, rows.Select(static row => row!.Verdict).ToArray());
    }
}
