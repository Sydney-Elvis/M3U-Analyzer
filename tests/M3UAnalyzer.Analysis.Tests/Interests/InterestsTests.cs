using M3UAnalyzer.Analysis.Counts;
using M3UAnalyzer.Analysis.Interests;
using M3UAnalyzer.Analysis.Matching;
using M3UAnalyzer.Domain.Catalog;

namespace M3UAnalyzer.Analysis.Tests.Interests;

[TestClass]
public sealed class InterestsTests
{
    private static PickSet Picks(string picks) => new(picks.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(static text => Pick.Parse(text) ?? throw new ArgumentException(text)));

    private static PlaceReading Where(string? group, string name = "Orbit One") =>
        WorkBuilder.Build([new MatchInput(1, ContentType.Live, name, group, null)]).Works.Single().Where;

    [TestMethod]
    [DataRow("language:it", "Italy", Interest.Mine)]
    [DataRow("language:it", "Switzerland", Interest.Unknown)]
    [DataRow("country:CH", "Switzerland", Interest.Mine)]
    [DataRow("language:it", "Canada", Interest.Other)]
    [DataRow("language:fr", "Canada", Interest.Unknown)]
    [DataRow("language:fr", "CA | Francais", Interest.Mine)]
    [DataRow("country:FR", "CA | Francais", Interest.Other)]
    [DataRow("language:it", "USA | International Package", Interest.Unknown)]
    [DataRow("region:NORDIC", "Sweden", Interest.Mine)]
    [DataRow("region:NORDIC", "Nordic | Events", Interest.Mine)]
    [DataRow("country:SE", "Nordic | Events", Interest.Unknown)]
    [DataRow("country:IT", "Nordic | Events", Interest.Other)]
    [DataRow("country:US,language:it", "USA | News", Interest.Mine)]
    [DataRow("country:US,language:it", "Italy", Interest.Mine)]
    [DataRow("country:US,language:it", "France", Interest.Other)]
    [DataRow("country:US", "News", Interest.Unknown)]
    [DataRow("country:US", "EN | Ultra", Interest.Unknown)]
    [DataRow("country:IT", "EN | Ultra", Interest.Other)]
    [DataRow("region:ARAB", "AR | Kids", Interest.Mine)]
    [DataRow("region:ARAB", "AR | Egypt", Interest.Mine)]
    [DataRow("", "Italy", Interest.Other)]
    public void Judge_SaysMineOtherOrUnknown(string picks, string group, Interest expected) => Assert.AreEqual(expected, Picks(picks).Judge(Where(group)));

    [TestMethod]
    public void ItalianFromCanada_IsForSomeoneWhoPicksTheLanguage_NotTheCountry()
    {
        var where = Where("Canada", "CA | (IT) Orbit News");
        Assert.AreEqual(Interest.Mine, Picks("language:it").Judge(where));
        Assert.AreEqual(Interest.Other, Picks("country:IT").Judge(where));
    }

    [TestMethod]
    public void EveryPick_IsReadBack_AndHasAName()
    {
        Assert.IsTrue(Pick.All.Count > 100);
        foreach (var pick in Pick.All)
        {
            Assert.AreEqual(pick, Pick.Parse(pick.ToString()));
            Assert.AreNotEqual(pick.Code, pick.Name);
        }

        Assert.IsNull(Pick.Parse("country:XX"));
    }

    [TestMethod]
    [DataRow("language:it")]
    [DataRow("country:US,language:it")]
    [DataRow("region:NORDIC,language:fr,country:AR")]
    [DataRow("region:LAT,language:en")]
    public void Counts_AddUp_AndOpenToThemselves(string text)
    {
        var random = new Random(3);
        string?[] groups = ["USA | News", "Italy", "Switzerland", "Canada", "CA | Francais", "Nordic | Events", "AR | Kids", "UK | International", "LAT SPORTS", "24/7 | Drama", "XXX", "IT | Movies", "Comedy", null];
        var catalog = CountCatalog.Build(Enumerable.Range(0, 3000).Select(i => new MatchInput(
            i, new[] { ContentType.Live, ContentType.Vod, ContentType.Series }[random.Next(3)], $"Orbit {random.Next(700)}", groups[random.Next(groups.Length)], null)).ToList());
        var tally = InterestTally.Build(catalog);
        var picks = Picks(text);

        foreach (var type in new[] { ContentType.Live, ContentType.Vod, ContentType.Series })
        {
            var regular = catalog.List.Works.Count(work => work.Content == ContentKind.Regular
                && (type == ContentType.Vod ? work.Kind == WorkKind.Movie : type == ContentType.Series ? work.Kind == WorkKind.Series : work.Kind is WorkKind.Channel or WorkKind.LocalChannel));
            Assert.AreEqual(regular, tally.Total(type));
            Assert.AreEqual(regular, Enum.GetValues<Interest>().Sum(interest => tally.Count(type, picks, interest)));
            foreach (var interest in Enum.GetValues<Interest>())
            {
                Assert.AreEqual(tally.Count(type, picks, interest), InterestTally.Positions(catalog, type, picks, interest).Count, $"{type} {interest}");
            }
        }
    }
}
