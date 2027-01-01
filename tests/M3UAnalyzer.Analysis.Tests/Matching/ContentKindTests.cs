using System.Reflection;
using M3UAnalyzer.Analysis.Matching;
using M3UAnalyzer.Domain.Catalog;

namespace M3UAnalyzer.Analysis.Tests.Matching;

[TestClass]
public sealed class ContentKindTests
{
    [TestMethod]
    [DataRow("18+ | Orbit 🔞", ContentKind.Adult)]
    [DataRow("XXX / Erotic", ContentKind.Adult)]
    [DataRow("FOR ADULTS", ContentKind.Adult)]
    [DataRow("Late Night 🔞", ContentKind.Adult)]
    [DataRow("24/7 | Adults", ContentKind.Adult)]
    [DataRow("Adult Replays", ContentKind.Adult)]
    [DataRow("Adult Swim", ContentKind.Regular)]
    [DataRow("Young Adult", ContentKind.Regular)]
    [DataRow("2018+ Movies", ContentKind.Regular)]
    [DataRow("España | Laliga Replay", ContentKind.Replay)]
    [DataRow("Football Replays - Monthly", ContentKind.Replay)]
    [DataRow("24/7 Replays", ContentKind.Replay)]
    [DataRow("24/7 | Drama", ContentKind.Loop)]
    [DataRow("India 24/7", ContentKind.Loop)]
    [DataRow("124/78", ContentKind.Regular)]
    [DataRow("USA | News", ContentKind.Regular)]
    [DataRow("", ContentKind.Regular)]
    [DataRow(null, ContentKind.Regular)]
    public void Group_SaysWhatKindALiveEntryIs(string? group, ContentKind expected) =>
        Assert.AreEqual(expected, ContentKindReader.Read(ContentType.Live, group, isEvent: false));

    [TestMethod]
    public void Event_ComesAfterAdultAndReplay_AndBeforeLoop()
    {
        Assert.AreEqual(ContentKind.Event, ContentKindReader.Read(ContentType.Live, "24/7 | Sports", isEvent: true));
        Assert.AreEqual(ContentKind.Event, ContentKindReader.Read(ContentType.Live, null, isEvent: true));
        Assert.AreEqual(ContentKind.Replay, ContentKindReader.Read(ContentType.Live, "Replays", isEvent: true));
        Assert.AreEqual(ContentKind.Adult, ContentKindReader.Read(ContentType.Live, "XXX", isEvent: true));
    }

    [TestMethod]
    public void OnlyLiveEntries_AreLoops() => Assert.AreEqual(ContentKind.Regular, ContentKindReader.Read(ContentType.Vod, "24/7 | Drama", isEvent: false));

    [TestMethod]
    public void TitleAlone_SaysNothing()
    {
        var use = WorkBuilder.Build([new MatchInput(1, ContentType.Vod, "Adult Education XXX Replay (2019)", "Comedy", null)]).Entries.Single();
        Assert.AreEqual(ContentKind.Regular, use.Content);
    }

    [TestMethod]
    public void EveryLanguageAndRegion_HasAName()
    {
        // Read by reflection: the table of places is internal.
        var places = typeof(PlaceNames).Assembly.GetType("M3UAnalyzer.Analysis.Matching.Places", throwOnError: true)!;
        var byCode = (System.Collections.IDictionary)places.GetField("ByCode", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
        foreach (var place in byCode.Values)
        {
            var (code, region, languages) = Facts(place!);
            Assert.IsTrue(!region || PlaceNames.Place(code) != code, code);
            Assert.AreEqual(region, PlaceNames.Country(code) is null, code);
            foreach (var language in languages)
            {
                Assert.AreNotEqual(language, PlaceNames.Language(language), $"{code}: {language}");
            }
        }

        static (string, bool, IReadOnlyList<string>) Facts(object place) => (
            (string)place.GetType().GetProperty("Code")!.GetValue(place)!,
            (bool)place.GetType().GetProperty("IsRegion")!.GetValue(place)!,
            (IReadOnlyList<string>)place.GetType().GetProperty("Languages")!.GetValue(place)!);
    }
}
