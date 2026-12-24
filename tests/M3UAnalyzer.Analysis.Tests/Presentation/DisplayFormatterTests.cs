using M3UAnalyzer.Analysis.Presentation;
using M3UAnalyzer.Domain.Imports;

namespace M3UAnalyzer.Analysis.Tests.Presentation;

[TestClass]
public sealed class DisplayFormatterTests
{
    [TestMethod]
    public void Section_DistinguishesUnknownFromZero()
    {
        Assert.AreEqual(new MetricDisplay("1,234", MetricKind.Value, null), DisplayFormatter.Section(SectionStatus.Ok, 1234, null));
        Assert.AreEqual(new MetricDisplay("0", MetricKind.Zero, "Imported; the source has none."), DisplayFormatter.Section(SectionStatus.Ok, 0, null));
        Assert.AreEqual(new MetricDisplay("Not imported", MetricKind.NotRequested, "Not requested for this source."), DisplayFormatter.Section(SectionStatus.NotRequested, 0, null));
        Assert.AreEqual(new MetricDisplay("Not available", MetricKind.NotSupported, "This source type cannot provide it."), DisplayFormatter.Section(SectionStatus.NotSupported, 0, null));
        Assert.AreEqual(new MetricDisplay("Unknown", MetricKind.Unknown, "No result was recorded for this section."), DisplayFormatter.Section(null, 0, null));
    }

    [TestMethod]
    public void Section_Failed_ShowsRedactedDetail()
    {
        var display = DisplayFormatter.Section(SectionStatus.Failed, 0, "HTTP 500 from http://example.invalid/player_api.php?username=alice&password=s3cret");

        Assert.AreEqual("Failed", display.Text);
        Assert.AreEqual(MetricKind.Failed, display.Kind);
        Assert.AreEqual("HTTP 500 from http://example.invalid/player_api.php?username=***&password=***", display.Detail);
        Assert.AreEqual("No details.", DisplayFormatter.Section(SectionStatus.Failed, 0, null).Detail);
    }

    [TestMethod]
    [DataRow(0L, "0")]
    [DataRow(999L, "999")]
    [DataRow(1234L, "1,234")]
    [DataRow(1234567L, "1,234,567")]
    public void Count_UsesInvariantGrouping(long value, string expected)
    {
        Assert.AreEqual(expected, DisplayFormatter.Count(value));
    }

    [TestMethod]
    [DataRow(1L, 3L, "33.3%")]
    [DataRow(0L, 5L, "0.0%")]
    [DataRow(5L, 5L, "100.0%")]
    [DataRow(2L, 3L, "66.7%")]
    [DataRow(0L, 0L, "n/a")]
    [DataRow(7L, 0L, "n/a")]
    public void Percent_HasExplicitDenominatorRule(long numerator, long denominator, string expected)
    {
        Assert.AreEqual(expected, DisplayFormatter.Percent(numerator, denominator));
    }

    [TestMethod]
    public void Percent_Negative_Throws()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => DisplayFormatter.Percent(-1, 3));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => DisplayFormatter.Percent(1, -3));
    }

    [TestMethod]
    [DataRow(0, "just now")]
    [DataRow(59, "just now")]
    [DataRow(60, "1 min ago")]
    [DataRow(3599, "59 min ago")]
    [DataRow(3600, "1 h ago")]
    [DataRow(172799, "47 h ago")]
    [DataRow(172800, "2 days ago")]
    public void Age_IsHumanReadable(int secondsAgo, string expected)
    {
        var now = new DateTime(2026, 10, 15, 12, 0, 0, DateTimeKind.Utc);

        Assert.AreEqual(expected, DisplayFormatter.Age(now.AddSeconds(-secondsAgo), now));
    }
}
