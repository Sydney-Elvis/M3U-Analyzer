using System.Diagnostics;
using M3UAnalyzer.Analysis.Guides;
using M3UAnalyzer.Domain.Epg;

namespace M3UAnalyzer.Analysis.Tests.Guides;

[TestClass]
public sealed class GuideLinkerTests
{
    // The channels of tests/Fixtures/xmltv/guide-small.xml, including the undeclared one.
    private static readonly EpgChannelSummary[] SmallGuide =
    [
        Channel("cnn.us", "CNN", 12), Channel("bbcnews.uk", "BBC News", 5), Channel("espn.us", "ESPN", 3),
        Channel("sky.sports", "Sky Sports Main Event"), Channel("tsn1.ca", "TSN 1"), Channel("pbs.us", "PBS", 2),
        Channel("hbo.east", "HBO East", 0), Channel("nomatch.channel", "Unmatched Channel"), Channel("ghost.channel", "ghost.channel"),
    ];

    private static EpgChannelSummary Channel(string id, string name, int programmes = 1) => new(id, name, true, programmes, null, null);

    /// <summary>The link of one entry as "id rule", with "~" in front when approximate, or "none".</summary>
    private static string Link(EpgChannelSummary[] guide, string? title, string? group = null, string? tvgId = null, string? tvgName = null)
    {
        var link = GuideLinker.Link(guide, [new GuideCandidate(7, title, group, tvgId, tvgName)]).SingleOrDefault();
        return link is null ? "none" : $"{(link.Approximate ? "~" : string.Empty)}{link.GuideChannelId} {link.Rule}";
    }

    [TestMethod]
    public void DefectsFixture_LinksEightEntriesById()
    {
        // The 14 live entries of tests/Fixtures/m3u/defects-small.m3u; the id is the fixture index.
        GuideCandidate[] items =
        [
            new(0, "US: CNN HD", "News", "cnn.us", "CNN"), new(1, "UK: BBC News", "News", "bbcnews.uk", "BBC News"),
            new(2, "US: CNN HD", "News", "cnn.us", "CNN"), new(4, "ESPN", "Sports", "espn.us", "ESPN, Inc"),
            new(5, "Orphan Channel", null, "nogroup.1", null), new(6, "Sky Sports Main Event FHD", "Sports", "sky.sports", null),
            new(7, "", "News", "empty.title", "Empty Title Fallback"), new(8, "", "News", null, null),
            new(13, "Local Access", "Local", "local.1", null), new(14, "HBO East", "Movies Channels", "hbo.east", null),
            new(15, "PBS HD", "News", "pbs.us", null), new(16, "TSN 1 CA", "Sports", "tsn1.ca", null),
            new(17, "NFL 01: Bears vs Packers 8:20 PM ET", "PPV EVENTS", null, null), new(18, "Upper Case Attrs", "News", "upper.1", null),
        ];

        var links = GuideLinker.Link(SmallGuide, items);

        CollectionAssert.AreEqual(
            new[] { "0:cnn.us", "1:bbcnews.uk", "2:cnn.us", "4:espn.us", "6:sky.sports", "14:hbo.east", "15:pbs.us", "16:tsn1.ca" },
            links.Select(static link => $"{link.ItemId}:{link.GuideChannelId}").ToArray());
        Assert.IsTrue(links.All(static link => link is { Rule: GuideLinkRule.GuideId, Approximate: false }));
    }

    [TestMethod]
    [DataRow("Anything", " CNN.US ", null, "cnn.us GuideId")]
    [DataRow("bbc news", null, null, "bbcnews.uk SameName")]
    [DataRow("BBC News", "wrong.id", null, "bbcnews.uk SameName")]
    [DataRow("", null, "ESPN", "espn.us SameName")]
    [DataRow("US: CNN HD", null, null, "cnn.us ReadName")]
    [DataRow("US| ESPN FHD", "", null, "espn.us ReadName")]
    [DataRow("Channel X", null, "PBS 4K", "pbs.us ReadName")]
    [DataRow("ghost.channel", "ghost.channel", null, "ghost.channel GuideId")]
    public void EachRule_FindsItsChannel(string title, string? tvgId, string? tvgName, string expected) =>
        Assert.AreEqual(expected, Link(SmallGuide, title, null, tvgId, tvgName));

    [TestMethod]
    [DataRow("UK: CNN")]
    [DataRow("TSN 2")]
    [DataRow("CNN +1")]
    [DataRow("HBO West")]
    [DataRow("BBC News Extra")]
    [DataRow("")]
    [DataRow(null)]
    public void DifferentChannel_IsNotLinked(string? title) => Assert.AreEqual("none", Link(SmallGuide, title));

    [TestMethod]
    public void GroupCountry_Counts() => Assert.AreEqual("none", Link(SmallGuide, "CNN", "UK | News"));

    [TestMethod]
    public void NumberedChannels_AreNeverMixedUp()
    {
        EpgChannelSummary[] guide = [Channel("fs1.us", "Fox Sports 1"), Channel("fs2.us", "Fox Sports 2")];

        Assert.AreEqual("fs2.us ReadName", Link(guide, "US: Fox Sports 2 HD"));
        Assert.AreEqual("none", Link([guide[0]], "US: Fox Sports 2 HD"));
    }

    [TestMethod]
    public void EastAgainstNoFeed_IsApproximate()
    {
        Assert.AreEqual("~hbo.east ReadName", Link(SmallGuide, "US: HBO"));
        Assert.AreEqual("~hbo.us ReadName", Link([Channel("hbo.us", "HBO")], "HBO East"));
    }

    [TestMethod]
    public void SeveralCountries_PickTheEntrysOwn_OrAreApproximate()
    {
        EpgChannelSummary[] guide = [Channel("news24.uk", "News 24", 50), Channel("news24.au", "News 24"), Channel("news24", "News 24", 99)];

        Assert.AreEqual("news24.au ReadName", Link(guide, "AU: News 24 HD"));
        Assert.AreEqual("~news24 SameName", Link(guide, "News 24"));
        Assert.AreEqual("~news24.uk SameName", Link(guide[..2], "News 24"));
    }

    [TestMethod]
    public void OneChannelWrittenTwice_UsesTheOneWithMoreListings()
    {
        EpgChannelSummary[] guide = [Channel("CNN.us", "CNN", 3), Channel("CNN.HD.us2", "CNN HD", 40)];

        Assert.AreEqual("CNN.HD.us2 ReadName", Link(guide, "US: CNN FHD"));
    }

    [TestMethod]
    public void SameNameTwice_WithoutACountry_IsApproximate() =>
        Assert.AreEqual("~b ReadName", Link([Channel("a", "Kanal Eins", 1), Channel("b", "Kanal Eins HD", 2)], "Kanal Eins 4K"));

    [TestMethod]
    public void LocalStations_NeedTheSameCallSign()
    {
        EpgChannelSummary[] guide = [Channel("1", "NBC (KZZA) Springfield"), Channel("2", "NBC (KZZB) Shelbyville")];

        Assert.AreEqual("2 ReadName", Link(guide, "US | NBC Shelbyville (KZZB) HD"));
        Assert.AreEqual("none", Link(guide, "US | NBC Ogdenville (KZZC) HD"));
    }

    [TestMethod]
    public void IdsThatDifferOnlyInCase_PreferTheExactOne()
    {
        EpgChannelSummary[] guide = [Channel("ABC.x", "One"), Channel("abc.x", "Two")];

        Assert.AreEqual("abc.x GuideId", Link(guide, "Three", tvgId: "abc.x"));
        Assert.AreEqual("ABC.x GuideId", Link(guide, "Three", tvgId: "Abc.X"));
    }

    [TestMethod]
    public void EmptyInputs_GiveNoLinks()
    {
        Assert.AreEqual(0, GuideLinker.Link([], [new GuideCandidate(1, "CNN", null, "cnn.us", null)]).Count);
        Assert.AreEqual(0, GuideLinker.Link(SmallGuide, []).Count);
    }

    [TestMethod]
    public void LargeCatalog_IsFast()
    {
        var guide = Enumerable.Range(0, 10_000).Select(static i => Channel($"id{i}", $"Guide Sports {i}")).ToArray();
        var items = Enumerable.Range(0, 50_000).Select(static i => new GuideCandidate(i, $"US: Other Sports {i} HD", "Sports", $"x{i}", null)).ToArray();
        var timer = Stopwatch.StartNew();

        Assert.AreEqual(0, GuideLinker.Link(guide, items).Count);

        Assert.IsLessThan(10d, timer.Elapsed.TotalSeconds);
    }
}
