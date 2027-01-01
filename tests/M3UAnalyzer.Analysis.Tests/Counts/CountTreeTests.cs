using M3UAnalyzer.Analysis.Counts;
using M3UAnalyzer.Analysis.Matching;
using M3UAnalyzer.Domain.Catalog;

namespace M3UAnalyzer.Analysis.Tests.Counts;

[TestClass]
public sealed class CountTreeTests
{
    private static CountCatalog Catalog(params (ContentType Type, string Title, string? Group)[] items) =>
        CountCatalog.Build(items.Select(static (item, i) => new MatchInput(i + 100, item.Type, item.Title, item.Group, null)).ToList());

    private static readonly CountCatalog Small = Catalog(
        (ContentType.Live, "##### NEWS #####", "News"),
        (ContentType.Live, "US | Orbit News HD", "News"),
        (ContentType.Live, "US | Orbit News 4K", "Ultra"),
        (ContentType.Live, "UK | Orbit News", "News"),
        (ContentType.Live, "US | NBC 4 (WNBC)", "Local"),
        (ContentType.Live, "01. Redton vs Blueville 17:30", "Events"),
        (ContentType.Vod, "Copper Sky (2019)", "Films"),
        (ContentType.Vod, "4K Copper Sky (2019)", null),
        (ContentType.Vod, "...", "Films"),
        (ContentType.Series, "Love Hotel", "Shows"),
        (ContentType.Unknown, "Something", null));

    private static CountNode Find(CountNode node, string title) => All(node).Single(found => found.Title == title);

    private static IEnumerable<CountNode> All(CountNode node) => node.Parts.SelectMany(All).Prepend(node);

    private static string Show(IEnumerable<CountNode> nodes) => string.Join(", ", nodes.Select(static node => $"{node.Title} {node.Count}"));

    /// <summary>Every step and every split holds exactly the entries of the number it explains.</summary>
    private static void AssertAddsUp(CountCatalog catalog, CountNode node)
    {
        foreach (var step in All(node))
        {
            Assert.AreEqual(step.Entries.Count, step.Count, step.Title);
            if (step.Parts.Count > 0)
            {
                CollectionAssert.AreEquivalent(step.Entries.ToArray(), step.Parts.SelectMany(static part => part.Entries).ToArray(), step.Title);
            }

            foreach (var split in Enum.GetValues<CountSplit>())
            {
                var parts = CountTree.Split(catalog, step, split);
                Assert.IsTrue(parts.Count <= CountTree.MaxParts + 1, $"{step.Title} by {split}");
                CollectionAssert.AreEquivalent(step.Entries.ToArray(), parts.SelectMany(static part => part.Entries).ToArray(), $"{step.Title} by {split}");
            }
        }
    }

    [TestMethod]
    public void EveryEntry_HasOneOutcome_InOrder()
    {
        CollectionAssert.AreEqual(
            new[]
            {
                EntryOutcome.Heading, EntryOutcome.Title, EntryOutcome.Copy, EntryOutcome.Title, EntryOutcome.Title, EntryOutcome.Event,
                EntryOutcome.Title, EntryOutcome.Copy, EntryOutcome.Unreadable, EntryOutcome.Title, EntryOutcome.UnknownType,
            },
            Small.List.Entries.Select(static entry => entry.Outcome).ToArray());
        CollectionAssert.AreEqual(Small.Items.Select(static item => item.ItemId).ToArray(), Small.List.Entries.Select(static entry => entry.ItemId).ToArray());
    }

    [TestMethod]
    public void Live_StepsDownToWhatCompareCounts()
    {
        var live = CountTree.Section(Small, ContentType.Live);

        Assert.AreEqual(6, live.Count);
        Assert.AreEqual("List headings 1, Event slots 1, Names that cannot be read 0, Channel entries 4", Show(live.Parts));
        Assert.AreEqual("Extra copies 1, Different channels 3", Show(Find(live, "Channel entries").Parts));
        Assert.AreEqual("National channels 2, Local channels 1", Show(Find(live, "Different channels").Parts));
    }

    [TestMethod]
    public void TheLastStep_EqualsTheWorksOfCompare()
    {
        var works = Small.List.Works;
        Assert.AreEqual(works.Count(static work => work.Kind is WorkKind.Channel or WorkKind.LocalChannel), Find(CountTree.Section(Small, ContentType.Live), "Different channels").Count);
        Assert.AreEqual(works.Count(static work => work.Kind == WorkKind.Movie), Find(CountTree.Section(Small, ContentType.Vod), "Different movies").Count);
        Assert.AreEqual(works.Count(static work => work.Kind == WorkKind.Series), Find(CountTree.Section(Small, ContentType.Series), "Different series").Count);
    }

    [TestMethod]
    [DataRow(ContentType.Live)]
    [DataRow(ContentType.Vod)]
    [DataRow(ContentType.Series)]
    [DataRow(ContentType.Unknown)]
    public void Parts_AlwaysAddUp(ContentType type)
    {
        AssertAddsUp(Small, CountTree.Section(Small, type));

        var random = new Random(7);
        var large = Catalog(Enumerable.Range(0, 3000).Select(i => (
            (ContentType)random.Next(Enum.GetValues<ContentType>().Length),
            random.Next(12) switch { 0 => "#### X ####", 1 => $"PPV {i} |", 2 => "***", _ => $"US | Orbit {random.Next(900)} {(random.Next(2) == 0 ? "HD" : "4K")}" },
            random.Next(5) == 0 ? null : (string?)$"Group {random.Next(200)}")).ToArray());
        AssertAddsUp(large, CountTree.Section(large, type));
    }

    [TestMethod]
    public void Split_UsesTheBestQualityForTitles_AndTheOwnForEntries()
    {
        var live = CountTree.Section(Small, ContentType.Live);

        Assert.AreEqual("Not stated 1, UHD 1", Show(CountTree.Split(Small, Find(live, "National channels"), CountSplit.Quality)));
        Assert.AreEqual("UHD 1", Show(CountTree.Split(Small, Find(live, "Extra copies"), CountSplit.Quality)));
        Assert.AreEqual("US 2, UK 1", Show(CountTree.Split(Small, Find(live, "Different channels"), CountSplit.Country)));
        Assert.AreEqual("Films 2, No group 1", Show(CountTree.Split(Small, CountTree.Section(Small, ContentType.Vod), CountSplit.Group)));
        Assert.AreEqual("2019 1", Show(CountTree.Split(Small, Find(CountTree.Section(Small, ContentType.Vod), "Different movies"), CountSplit.Year)));
    }

    [TestMethod]
    [DataRow(51, 51, DisplayName = "one part too many is shown itself")]
    [DataRow(60, 51, DisplayName = "fifty parts and the others")]
    public void Split_KeepsTheLongListShort(int groups, int lines)
    {
        var catalog = Catalog(Enumerable.Range(0, groups).Select(static i => (ContentType.Live, $"Orbit {i}", (string?)$"Group {i:00}")).ToArray());

        var parts = CountTree.Split(catalog, CountTree.Section(catalog, ContentType.Live), CountSplit.Group);

        Assert.AreEqual(lines, parts.Count);
        Assert.AreEqual(groups, parts.Sum(static part => part.Count));
        Assert.AreEqual(groups == 60, parts[^1].Title == "Others (10 more)");
    }

    [TestMethod]
    public void Splits_OfferOnlyWhatSaysSomething()
    {
        var live = CountTree.Section(Small, ContentType.Live);

        CollectionAssert.AreEqual(new[] { CountSplit.Group }, CountTree.Splits(Small, Find(live, "Event slots")).ToArray());
        CollectionAssert.AreEqual(new[] { CountSplit.Group, CountSplit.Content, CountSplit.Country, CountSplit.Language, CountSplit.Quality, CountSplit.Copies }, CountTree.Splits(Small, live).ToArray());
        CollectionAssert.AreEqual(new[] { CountSplit.Group, CountSplit.Quality, CountSplit.Year, CountSplit.Copies }, CountTree.Splits(Small, CountTree.Section(Small, ContentType.Vod)).ToArray());
    }

    [TestMethod]
    public void Split_ByKindOfContentAndLanguage()
    {
        var catalog = Catalog(
            (ContentType.Live, "##### NEWS #####", "USA | News"),
            (ContentType.Live, "Orbit News", "24/7 | Orbit"),
            (ContentType.Live, "Orbit News", "Favourites"),
            (ContentType.Live, "Orbit Laughs", "24/7 | Orbit"),
            (ContentType.Live, "Orbit Uno", "ITALY"),
            (ContentType.Live, "Orbit Kids", "AR | Kids"),
            (ContentType.Live, "01. Redton vs Blueville 17:30", "24/7 | Orbit"),
            (ContentType.Vod, "Copper Sky (2019)", "IT | Movies"),
            (ContentType.Vod, "Lake House (2019)", "XXX"),
            (ContentType.Vod, "Red Cup Final (2019)", "Football Replays"));
        var live = CountTree.Section(catalog, ContentType.Live);
        var movies = Find(CountTree.Section(catalog, ContentType.Vod), "Different movies");

        // Entries stand for themselves; a title that is also listed as a normal channel is one.
        Assert.AreEqual("Regular 3, 24/7 loops 2, Event slots 1, List headings 1", Show(CountTree.Split(catalog, live, CountSplit.Content)));
        Assert.AreEqual("Regular 3, 24/7 loops 1", Show(CountTree.Split(catalog, Find(live, "Different channels"), CountSplit.Content)));
        Assert.AreEqual("Not stated 2, Arabic 1, Italian 1", Show(CountTree.Split(catalog, Find(live, "Different channels"), CountSplit.Language)));
        Assert.AreEqual("Not stated 2, Arabic 1, IT 1", Show(CountTree.Split(catalog, Find(live, "Different channels"), CountSplit.Country)));
        Assert.AreEqual("Adult 1, Regular 1, Replays 1", Show(CountTree.Split(catalog, movies, CountSplit.Content)));
        CollectionAssert.IsSubsetOf(new[] { CountSplit.Content, CountSplit.Language }, CountTree.Splits(catalog, movies).ToArray());
        AssertAddsUp(catalog, live);
        AssertAddsUp(catalog, CountTree.Section(catalog, ContentType.Vod));
    }

    [TestMethod]
    public void Compared_SplitsTheTitlesOfOneKind()
    {
        var keys = Small.List.Works.Where(static work => work.Kind == WorkKind.Channel).Select(static work => work.Key).ToList();

        var node = CountTree.Compared(Small, WorkKind.Channel, "Alpha", new HashSet<string> { keys[0] }, new HashSet<string> { keys[1] });

        Assert.AreEqual("Different channels in Alpha 2", $"{node.Title} {node.Count}");
        Assert.AreEqual("In at least one other source 0, Only in Alpha 1, Unsure 1", Show(node.Parts));
        Assert.IsTrue(node.CountsTitles);
    }
}
