using M3UAnalyzer.Analysis.Duplicates;
using M3UAnalyzer.Analysis.Quality;
using M3UAnalyzer.Analysis.Reports;
using M3UAnalyzer.Domain.Catalog;
using M3UAnalyzer.Domain.Imports;
using M3UAnalyzer.Domain.Reports;

namespace M3UAnalyzer.Analysis.Tests.Quality;

[TestClass]
public sealed class QualityRulesTests
{
    private static readonly DateTime Now = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    private static readonly SnapshotAggregates Aggregates = new(
        "s", "Source", SnapshotStatus.Complete, Now.AddHours(-3), Now.AddHours(-3), null, null, null,
        [new SectionFact(CatalogSection.Live, SectionStatus.Ok, 14, null), new SectionFact(CatalogSection.Vod, SectionStatus.NotRequested, 0, null)],
        [], 20, 1, 2, 2, 1, 14, 2, 17, 1, 6);

    private static readonly DuplicateReport NoDuplicates = new([], [], []);

    [TestMethod]
    public void Evaluate_CountsGroupsAndEvents()
    {
        QualityGroupInput[] groups =
        [
            new(1, ContentType.Live, "News", 7), new(2, ContentType.Live, "Sports", 3), new(3, ContentType.Live, "Local", 1),
            new(4, ContentType.Live, "-----", 2), new(5, ContentType.Live, "Empty Category", 0),
        ];
        QualityItemInput[] items = [new(1, ContentType.Live, "NFL 01: Bears vs Packers 8:20 PM ET", "PPV EVENTS")];

        var findings = QualityRules.Evaluate(Aggregates, groups, items, NoDuplicates).ToDictionary(static f => f.RuleId);

        Assert.AreEqual((1, 5, "Local"), (findings["Q001"].Count, findings["Q001"].Denominator ?? -1, findings["Q001"].Samples[0]));
        Assert.AreEqual(1, findings["Q002"].Count);
        Assert.AreEqual((1, "-----"), (findings["Q003"].Count, findings["Q003"].Samples[0]));
        Assert.AreEqual(1, findings["Q008"].Count);
    }

    [TestMethod]
    public void Evaluate_AlwaysListsEveryRule()
    {
        var findings = QualityRules.Evaluate(Aggregates, [], [], NoDuplicates);

        CollectionAssert.AreEqual(
            Enumerable.Range(1, 11).Select(static n => $"Q{n:000}").ToArray(),
            findings.Select(static f => f.RuleId).ToArray());
    }

    [TestMethod]
    public void Overview_NeverShowsUnknownAsZero()
    {
        var report = OverviewReportBuilder.Build(Aggregates, Now);

        CollectionAssert.AreEqual(new[] { "14", "Not imported", "Unknown" }, report.Sections.Select(static card => card.Value.Text).ToArray());
        Assert.IsTrue(report.Account.All(static card => card.Value.Text == "Unknown"));
        Assert.AreEqual("Imported 3 h ago", report.Freshness);
    }
}
