using M3UAnalyzer.Analysis.Matching;
using M3UAnalyzer.Domain.Catalog;

namespace M3UAnalyzer.Analysis.Tests.Matching;

[TestClass]
public sealed class PlaceReaderTests
{
    private static Work Build(ContentType type, string? group, string name) => WorkBuilder.Build([new MatchInput(1, type, name, group, null)]).Works.Single();

    [TestMethod]
    // The group says more than a code in the name.
    [DataRow("USA | Local CW", "IL | CHICAGO | MY50 - WZZA", "US", "US", "en")]
    [DataRow("USA | Local CW", "CA | Fresno CW 59 KZZA", "US", "US", "en")]
    [DataRow("ITALY", "CA | (IT) Orbit News", "IT", "IT", "it")]
    [DataRow("Czech Republic | Sports", "Orbit Sport", "CZ", "CZ", "cs")]
    [DataRow("🇳🇿 New Zealand", "Orbit One", "NZ", "NZ", "en")]
    [DataRow("España | General", "Orbit Uno", "ES", "ES", "es")]
    [DataRow("Philippine", "Orbit Pinoy", "PH", "PH", null)]
    [DataRow("AL | Albania - Shqipëria", "Orbit Nje", "AL", "AL", "sq")]
    [DataRow("IRE| Orbit (Live)", "Orbit One", "IE", "IE", "en")]
    [DataRow("South Africa | DSTV", "Orbit One", "ZA", "ZA", null)]
    // A region gives way to a country.
    [DataRow("LAT DEPORTES", "MX | Orbit Deportes", "MX", "MX", "es")]
    [DataRow("LAT DEPORTES", "Orbit Deportes", "LAT", "LAT", "es")]
    [DataRow("Nordic | Orbit Events", "SE|Orbit 5", "SE", "SE", "sv")]
    [DataRow("Nordic | Orbit Events", "Orbit 5", null, "NORDIC", null)]
    [DataRow("EX-YU | Croatia", "Orbit Jedan", "HR", "HR", "hr")]
    [DataRow("Caribbean", "Orbit One", null, "CARIB", null)]
    // "AR" is Arabic or Argentina.
    [DataRow("AR | Kids", "AR: Orbit Kids", null, "ARAB", "ar")]
    [DataRow("AR | Egypt - مصر", "Orbit One", "EG", "EG", "ar")]
    [DataRow("AR | Kids", "SA: Orbit Kids", "SA", "SA", "ar")]
    [DataRow("Argentina", "ARG: Orbit Uno", "AR", "AR", "es")]
    [DataRow("Football", "AR: Orbit Uno", "AR", "AR", "es")]
    // Language apart from country.
    [DataRow("CANADA ENTERTAINMENT", "CA | (IT) Orbit News", "CA", "CA", "it")]
    [DataRow("CANADA ENTERTAINMENT", "CA-FR | Orbite", "CA", "CA", "fr")]
    [DataRow("CA | Français ⚜️", "CA: Orbite", "CA", "CA", "fr")]
    [DataRow("USA | Latino", "US: Orbit Uno", "US", "US", "es")]
    [DataRow("USA | Local Univision", "TX | Houston | Orbit 45 KZZA", "US", "US", "es")]
    [DataRow("USA TELEMUNDO LOCALES", "Orbit 47", "US", "US", "es")]
    [DataRow("USA | International Package", "US Orbit Italia", "US", "US", null)]
    [DataRow("EN✦ Orbit Kids", "Orbit One", null, null, "en")]
    // Nothing to go by, or words that only look like codes.
    [DataRow("NO EVENTS", "Orbit 1", null, null, null)]
    [DataRow("IN HD", "Orbit 1", null, null, null)]
    [DataRow("24/7 | Italy", "Orbit 1", null, null, null)]
    [DataRow("India/Pakistan | Sports", "Orbit 1", null, null, null)]
    [DataRow("Romance", "Orbit 1", null, null, null)]
    [DataRow(null, "Orbit 1", null, null, null)]
    [DataRow(null, "UK | Orbit 1", "UK", "UK", "en")]
    public void Channel_HasPlaceAndLanguage(string? group, string name, string? country, string? place, string? language)
    {
        var work = Build(ContentType.Live, group, name);
        Assert.AreEqual((country, place, language), (work.Country, work.Where.Place, work.Where.Language));
    }

    [TestMethod]
    public void PlaceWithSeveralLanguages_SaysWhichArePossible()
    {
        CollectionAssert.AreEqual(new[] { "de", "fr", "it" }, Build(ContentType.Live, "Switzerland", "Orbit Eins").Where.PossibleLanguages.ToArray());
        Assert.AreEqual(0, Build(ContentType.Live, "Italy", "Orbit Uno").Where.PossibleLanguages.Count);
        Assert.AreEqual(0, Build(ContentType.Live, null, "Orbit Uno").Where.PossibleLanguages.Count);
    }

    [TestMethod]
    public void Movie_TakesPlaceFromItsGroup_ButKeepsItsIdentity()
    {
        foreach (var type in new[] { ContentType.Vod, ContentType.Series })
        {
            var plain = Build(type, "Comedy", "Orbit (2019)");
            var italian = Build(type, "IT | Movies", "Orbit (2019)");
            Assert.AreEqual((plain.Key, plain.Country), (italian.Key, italian.Country));
            Assert.AreEqual(("IT", "it"), (italian.Where.Place, italian.Where.Language));
            Assert.AreEqual(PlaceReading.Unknown, plain.Where);
        }
    }

    [TestMethod]
    public void EveryCodeAChannelNameCanState_IsAKnownPlace()
    {
        foreach (var code in new[] { "US", "UK", "CA", "AU", "NZ", "IE", "FR", "DE", "IT", "ES", "PT", "BR", "MX", "LAT", "AR", "CO", "PE", "CL", "NL", "BE", "CH", "AT", "PL", "RO", "GR", "TR", "RU", "IN", "PK", "PH", "DK", "SE", "NO", "FI", "AL", "BG", "CZ", "HU", "IL", "AE", "SA", "ZA", "ID" })
        {
            Assert.AreEqual(code, Build(ContentType.Live, null, $"{code} | Orbit").Country, code);
        }
    }
}
