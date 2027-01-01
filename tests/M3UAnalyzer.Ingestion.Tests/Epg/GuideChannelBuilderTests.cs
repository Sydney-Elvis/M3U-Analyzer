using M3UAnalyzer.Domain.Epg;
using M3UAnalyzer.Ingestion.Epg;

namespace M3UAnalyzer.Ingestion.Tests.Epg;

[TestClass]
public sealed class GuideChannelBuilderTests
{
    [TestMethod]
    public void SmallGuide_KeepsEveryChannelAndProgramme()
    {
        var xml = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "xmltv", "guide-small.xml"));

        var (channels, unusable) = GuideChannelBuilder.Build(XmltvImportReader.Read("g", xml).Catalogue);

        Assert.AreEqual(0, unusable);
        CollectionAssert.AreEqual(
            new[] { "bbcnews.uk:5", "cnn.us:12", "espn.us:3", "ghost.channel:1", "hbo.east:0", "nomatch.channel:1", "pbs.us:2", "sky.sports:1", "tsn1.ca:1" },
            channels.Select(static channel => $"{channel.XmltvChannelId}:{channel.Programmes.Count}").ToArray());
        var espn = channels.Single(static channel => channel.XmltvChannelId == "espn.us");
        Assert.AreEqual(new GuideProgramme(new(2026, 10, 15, 10, 0, 0, TimeSpan.Zero), new(2026, 10, 15, 12, 0, 0, TimeSpan.Zero), TitleFingerprint.Of("SportsCenter"), false), espn.Programmes[0]);
        Assert.IsFalse(channels.Single(static channel => channel.XmltvChannelId == "ghost.channel").IsDeclared);
    }

    [TestMethod]
    public void BackwardsProgrammes_AreCounted_AndDescriptionsNoticed()
    {
        const string Xml = """
            <tv>
              <programme start="20261015100000 +0000" stop="20261015100000 +0000" channel="a"><title>Zero</title></programme>
              <programme start="20261015110000 +0000" stop="20261015100000 +0000" channel="a"><title>Backwards</title></programme>
              <programme start="20261015120000 +0000" stop="20261015130000 +0000" channel="a"><title>Good</title><desc>About it</desc></programme>
            </tv>
            """;

        var (channels, unusable) = GuideChannelBuilder.Build(XmltvImportReader.Read("g", Xml).Catalogue);

        Assert.AreEqual(2, unusable);
        Assert.IsTrue(channels.Single().Programmes.Single().HasDescription);
    }
}
