using System.Diagnostics;
using M3UAnalyzer.Analysis.Matching;
using M3UAnalyzer.Domain.Catalog;

namespace M3UAnalyzer.Analysis.Tests.Matching;

[TestClass]
public sealed class MatcherTests
{
    private static MatchInput Input(ContentType type, string title, string? group = null, string? tmdb = null) => new(1, type, title, group, tmdb);

    private static IReadOnlyList<MatchResult> Run(IReadOnlyList<MatchInput> a, IReadOnlyList<MatchInput> b, IReadOnlyList<MatchDecision>? decisions = null) =>
        Matcher.Run(WorkBuilder.Build(a).Works, WorkBuilder.Build(b).Works, decisions);

    private static string Outcome(MatchInput a, MatchInput b)
    {
        var pair = Run([a], [b]).FirstOrDefault(static match => match.A is not null && match.B is not null);
        return pair is null ? "No" : pair.Level.ToString();
    }

    [TestMethod]
    [DataRow("NBA 03: 6PM Red City vs Blue Town", ChannelSkip.Event)]
    [DataRow("01. Redton vs Blueville 17:30", ChannelSkip.Event)]
    [DataRow("Orbit+ | Event 58", ChannelSkip.Event)]
    [DataRow("PPV 08 |", ChannelSkip.Event)]
    [DataRow("Sports 28 :", ChannelSkip.Event)]
    [DataRow("US | Orbit News 24", ChannelSkip.None)]
    public void Read_LeavesOutEventSlots(string name, ChannelSkip expected) =>
        Assert.AreEqual(expected, ChannelNameReader.Read(name, null).Skip);

    [TestMethod]
    public void LabelledPairs_GiveTheExpectedAnswers()
    {
        var lines = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Fixtures", "matching", "pairs.tsv"))
            .Where(static line => line.Length > 0 && line[0] != '#').Select(static line => line.Split('\t')).ToList();
        Assert.IsTrue(lines.Count >= 250, $"only {lines.Count} pairs");

        var wrong = new List<string>();
        var falseSame = 0;
        foreach (var cell in lines)
        {
            var type = cell[0] switch { "movie" => ContentType.Vod, "series" => ContentType.Series, _ => ContentType.Live };
            var actual = Outcome(Input(type, cell[1], cell[2]), Input(type, cell[3], cell[4]));
            if (actual != cell[5])
            {
                wrong.Add($"{cell[1]} | {cell[3]}: expected {cell[5]}, got {actual}");
                falseSame += actual.StartsWith("Same", StringComparison.Ordinal) ? 1 : 0;
            }
        }

        Assert.AreEqual(0, falseSame, string.Join('\n', wrong));
        Assert.AreEqual(0, wrong.Count, string.Join('\n', wrong));
    }

    [TestMethod]
    public void DatabaseId_MatchesDifferentSpellings_ButNotWhenItIsAPlaceholder()
    {
        var a = Input(ContentType.Series, "Love Hotel", tmdb: "77");
        var b = Input(ContentType.Series, "Network's Love Hotel (2025)", tmdb: "77");
        Assert.AreEqual("Unsure", Outcome(a, b));
        Assert.AreEqual("Same", Outcome(Input(ContentType.Series, "Love Hotel", tmdb: "77"), Input(ContentType.Series, "Love Hotel (2025)", tmdb: "77")));
        Assert.AreEqual("Same", Outcome(Input(ContentType.Vod, "Alpha - 2019", tmdb: "5"), Input(ContentType.Vod, "Alfa (2019)", tmdb: "5")));

        var placeholder = Enumerable.Range(0, Matcher.MaxWorksPerTmdbId + 1).Select(i => Input(ContentType.Series, $"Show {i} (2019)", tmdb: "1")).ToList();
        Assert.IsFalse(Run([Input(ContentType.Series, "Other (2019)", tmdb: "1")], placeholder).Any(static m => m.A is not null && m.B is not null));
    }

    [TestMethod]
    public void Copies_AreOneWork_WithTheBestQuality()
    {
        var list = WorkBuilder.Build(
        [
            Input(ContentType.Vod, "Copper Sky (2019)"), Input(ContentType.Vod, "4K Copper Sky (2019)"),
            Input(ContentType.Live, "US | Orbit News HD"), Input(ContentType.Live, "US | Orbit News FHD"),
            Input(ContentType.Live, "▂ ▄ ▅ SPORTS ▅ ▄ ▂"), Input(ContentType.Live, "US (Arena 4) | Final (2026-01-01 10:00:00)"),
        ]);

        Assert.AreEqual(2, list.Works.Count);
        Assert.IsTrue(list.Works.All(static work => work.Copies == 2));
        Assert.AreEqual((1, 1), (list.Headings, list.Events));
    }

    [TestMethod]
    public void EachWork_IsUsedOnce_AndDecisionsAreKept()
    {
        var a = new[] { Input(ContentType.Live, "US | Orbit News") };
        var b = new[] { Input(ContentType.Live, "US | Orbit News"), Input(ContentType.Live, "UK | Orbit News"), Input(ContentType.Live, "US | Orbit Sport") };

        var first = Run(a, b);
        Assert.AreEqual(1, first.Count(static m => m.Level == MatchLevel.Same));
        Assert.AreEqual(2, first.Count(static m => m.Level == MatchLevel.OnlyB));

        var keyA = first[0].A!.Key;
        var rejected = Run(a, b, [new MatchDecision(keyA, first[0].B!.Key, false)]);
        Assert.IsFalse(rejected.Any(static m => m.A is not null && m.B is not null));

        var sport = first.Single(static m => m.B?.Name == "US | Orbit Sport").B!.Key;
        var confirmed = Run(a, b, [new MatchDecision(keyA, sport, true)]);
        Assert.IsTrue(confirmed.Any(static m => m.Confirmed && m.B!.Name == "US | Orbit Sport"));
    }

    [TestMethod]
    public void FiftyThousandByFiftyThousand_TakesUnderTenSeconds()
    {
        static List<MatchInput> Catalog(int offset) => Enumerable.Range(offset, 50_000)
            .Select(i => Input(i % 2 == 0 ? ContentType.Vod : ContentType.Live, i % 2 == 0 ? $"Film {i} (2019)" : $"US | Channel {i} HD")).ToList();
        var a = Catalog(0);
        var b = Catalog(25_000);

        var timer = Stopwatch.StartNew();
        var matches = Run(a, b);
        timer.Stop();

        Console.WriteLine($"{timer.ElapsedMilliseconds} ms");
        Assert.AreEqual(25_000, matches.Count(static m => m.Level == MatchLevel.Same));
        Assert.IsTrue(timer.Elapsed < TimeSpan.FromSeconds(10), $"{timer.Elapsed}");
    }
}
