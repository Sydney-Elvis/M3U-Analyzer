using System.Diagnostics;
using M3UAnalyzer.Analysis.Matching;
using M3UAnalyzer.Domain.Catalog;

namespace M3UAnalyzer.Analysis.Tests.Matching;

[TestClass]
public sealed class TitleRowsTests
{
    private static RowSource Channels(string id, params string[] names) =>
        new(id, WorkBuilder.Build(names.Select(static name => new MatchInput(1, ContentType.Live, name, null, null)).ToList()).Works);

    private static RowSource Movies(string id, params (string Title, string? Tmdb)[] titles) =>
        new(id, WorkBuilder.Build(titles.Select(static title => new MatchInput(1, ContentType.Vod, title.Title, null, title.Tmdb)).ToList()).Works);

    private static RowDecision Answer(RowSource a, int workA, RowSource b, int workB, bool same) =>
        new(a.SourceId, b.SourceId, a.Works[workA].Key, b.Works[workB].Key, same);

    /// <summary>Each row as its names, "-" for an empty cell, "?" at the end when unsure; sorted.</summary>
    private static string[] Show(IReadOnlyList<TitleRow> rows) =>
        rows.Select(static row => string.Join(" / ", row.Cells.Select(static cell => cell?.Name ?? "-")) + (row.Unsure ? " ?" : string.Empty)).Order(StringComparer.Ordinal).ToArray();

    // A and B share a database id, B and C a name. A and C have nothing in common.
    private static readonly RowSource ChainA = Movies("a", ("Alpha - 2019", "5"));
    private static readonly RowSource ChainB = Movies("b", ("Alfa (2019)", "5"));
    private static readonly RowSource ChainC = Movies("c", ("Alfa (2019)", null));

    [TestMethod]
    public void SameEverywhere_IsOneSureRow()
    {
        var rows = TitleRows.Build([Channels("a", "US | Orbit News"), Channels("b", "US: Orbit News HD", "US | Summit TV"), Channels("c"), Channels("d", "US| Orbit News FHD")]);

        CollectionAssert.AreEqual(new[] { "- / US | Summit TV / - / -", "US | Orbit News / US: Orbit News HD / - / US| Orbit News FHD" }, Show(rows));
        Assert.AreEqual(3, rows.Single(static row => row.Cells[0] is not null).Links.Count);
    }

    [TestMethod]
    public void Chain_WhoseEndsDoNotMatch_IsUnsure()
    {
        var rows = TitleRows.Build([ChainA, ChainB, ChainC]);

        CollectionAssert.AreEqual(new[] { "Alpha - 2019 / Alfa (2019) / Alfa (2019) ?" }, Show(rows));
        Assert.AreEqual(2, rows[0].Links.Count);
    }

    [TestMethod]
    [DataRow(0, 1)]
    [DataRow(1, 2)]
    [DataRow(2, 0)]
    public void OneConfirmedLink_SettlesTheChain(int first, int second)
    {
        RowSource[] sources = [ChainA, ChainB, ChainC];

        var rows = TitleRows.Build(sources, [Answer(sources[first], 0, sources[second], 0, true)]);

        CollectionAssert.AreEqual(new[] { "Alpha - 2019 / Alfa (2019) / Alfa (2019)" }, Show(rows));
    }

    [TestMethod]
    public void ConfirmedLink_DoesNotVouchForAnotherDoubt()
    {
        // A, B and C are the unsure chain. D joins A only by the person's answer.
        RowSource[] sources = [ChainA, ChainB, ChainC, Movies("d", ("Something Else (1999)", null))];

        var rows = TitleRows.Build(sources, [Answer(sources[0], 0, sources[3], 0, true)]);

        CollectionAssert.AreEqual(new[] { "Alpha - 2019 / Alfa (2019) / Alfa (2019) / Something Else (1999) ?" }, Show(rows));
    }

    [TestMethod]
    public void RejectedPair_NeverMeets_NotEvenThroughAThirdSource()
    {
        RowSource[] sources = [Channels("a", "US | Orbit News"), Channels("b", "US | Orbit News HD"), Channels("c", "US | Orbit News FHD")];

        foreach (var answer in new[] { Answer(sources[0], 0, sources[2], 0, false), Answer(sources[2], 0, sources[0], 0, false) })
        {
            var rows = TitleRows.Build(sources, [answer]);

            CollectionAssert.AreEqual(new[] { "- / - / US | Orbit News FHD", "US | Orbit News / US | Orbit News HD / -" }, Show(rows));
            Assert.IsTrue(rows.All(static row => row.Near.Count == 1), "both rows say what they may also be");
        }
    }

    [TestMethod]
    public void OneSource_NeverAppearsTwiceInARow()
    {
        // B and C could be the same (East or not), but A has both.
        var rows = TitleRows.Build([Channels("a", "US | Orbit", "US | Orbit East"), Channels("b", "US | Orbit"), Channels("c", "US | Orbit East")]);

        CollectionAssert.AreEqual(new[] { "US | Orbit / US | Orbit / -", "US | Orbit East / - / US | Orbit East" }, Show(rows));
        Assert.IsTrue(rows.All(static row => row.Near.Single().Match.Level == MatchLevel.Unsure));
    }

    [TestMethod]
    public void UnsureLink_MakesTheRowUnsure_UntilAnswered()
    {
        RowSource[] sources = [Channels("a", "US | Orbit"), Channels("b", "US | Orbit East")];

        CollectionAssert.AreEqual(new[] { "US | Orbit / US | Orbit East ?" }, Show(TitleRows.Build(sources)));
        CollectionAssert.AreEqual(new[] { "US | Orbit / US | Orbit East" }, Show(TitleRows.Build(sources, [Answer(sources[1], 0, sources[0], 0, true)])));
        Assert.AreEqual(2, TitleRows.Build(sources, [Answer(sources[1], 0, sources[0], 0, false)]).Count);
    }

    [TestMethod]
    public void AnswersAboutOtherSources_AreIgnored()
    {
        RowSource[] sources = [Channels("a", "US | Orbit"), Channels("b", "US | Orbit")];

        Assert.AreEqual(1, TitleRows.Build(sources, [new RowDecision("a", "z", sources[0].Works[0].Key, sources[1].Works[0].Key, false)]).Count);
    }

    [TestMethod]
    public void WrongNumberOfSources_IsRejected()
    {
        var one = Channels("a");

        Assert.ThrowsExactly<ArgumentException>(() => TitleRows.Build([one]));
        Assert.ThrowsExactly<ArgumentException>(() => TitleRows.Build([one, one]));
        Assert.ThrowsExactly<ArgumentException>(() => TitleRows.Build([one, Channels("b"), Channels("c"), Channels("d"), Channels("e")]));
    }

    [TestMethod]
    public void TwoSources_GiveTheSameAnswersAsTheMatcher()
    {
        var sources = Catalogs(3_000);
        var matches = Matcher.Run(sources[0].Works, sources[1].Works);

        var rows = TitleRows.Build([sources[0], sources[1]]);

        CollectionAssert.AreEquivalent(
            matches.Select(static match => $"{match.A?.Key} / {match.B?.Key} {match.Level == MatchLevel.Unsure}").ToArray(),
            rows.Select(static row => $"{row.Cells[0]?.Key} / {row.Cells[1]?.Key} {row.Unsure}").ToArray());
    }

    [TestMethod]
    public void ColumnOrder_NeverChangesARow_AndEveryWorkIsUsedOnce()
    {
        var sources = Catalogs(3_000);
        string[]? expected = null;
        foreach (var order in Orders([0, 1, 2, 3]))
        {
            var rows = TitleRows.Build(order.Select(position => sources[position]).ToList());

            Assert.AreEqual(sources.Sum(static source => source.Works.Count), rows.Sum(static row => row.Cells.Count(static cell => cell is not null)));
            var actual = rows.Select(row => string.Join(" / ", Enumerable.Range(0, 4).Select(position => row.Cells[Array.IndexOf(order, position)]?.Key)) + $" {row.Kind} {row.Unsure} {row.Near.Count}").Order(StringComparer.Ordinal).ToArray();
            expected ??= actual;
            CollectionAssert.AreEqual(expected, actual, string.Join(',', order));
        }
    }

    [TestMethod]
    public void FourLargeCatalogs_TakeUnderTenSeconds()
    {
        var sources = Catalogs(50_000);
        var timer = Stopwatch.StartNew();

        TitleRows.Build(sources);

        Console.WriteLine($"{timer.ElapsedMilliseconds} ms");
        Assert.IsLessThan(10d, timer.Elapsed.TotalSeconds);
    }

    /// <summary>Four invented catalogs that overlap, with missing countries, years and ids, so that doubts and chains occur.</summary>
    private static List<RowSource> Catalogs(int size)
    {
        var result = new List<RowSource>();
        for (var source = 0; source < 4; source++)
        {
            var random = new Random(source);
            var items = new List<MatchInput>();
            for (var i = 0; i < size; i++)
            {
                var number = random.Next(size * 8 / 5);
                items.Add(i % 5 < 2
                    ? new MatchInput(i, ContentType.Live, (random.Next(3) == 0 ? string.Empty : "US: ") + $"Orbit {number}" + (random.Next(4) == 0 ? " East" : " HD"), null, null)
                    : new MatchInput(i, ContentType.Vod, $"Film {number}" + (random.Next(4) == 0 ? string.Empty : $" ({1950 + (number % 70)})"), null, random.Next(2) == 0 ? $"{number / 2}" : null));
            }

            result.Add(new RowSource($"source-{source}", WorkBuilder.Build(items).Works));
        }

        return result;
    }

    private static IEnumerable<int[]> Orders(int[] items) => items.Length == 1
        ? [items]
        : items.SelectMany(item => Orders(items.Where(other => other != item).ToArray()).Select(rest => (int[])[item, .. rest]));
}
