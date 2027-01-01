using System.Text;
using M3UAnalyzer.Domain.Epg;
using M3UAnalyzer.Ingestion.Epg;

namespace M3UAnalyzer.Ingestion.Tests.Epg;

[TestClass]
public sealed class GuideStreamReaderTests
{
    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", "xmltv", name);

    private static GuideContent Read(string xml, int batch = GuideStreamReader.DefaultBatch) =>
        GuideStreamReader.Read(new MemoryStream(Encoding.UTF8.GetBytes(xml)), null, CancellationToken.None, batch);

    private static string Describe(IReadOnlyList<GuideChannelData> channels) =>
        string.Join('\n', channels.Select(static channel => $"{channel.XmltvChannelId}|{channel.Name}|{channel.IsDeclared}|{string.Join(';', channel.Programmes)}"));

    [TestMethod]
    [DataRow("guide-small.xml", 1)]
    [DataRow("guide-small.xml", 3)]
    [DataRow("guide-small.xml", 2000)]
    [DataRow("guide-truncated.xml", 1)]
    [DataRow("guide-truncated.xml", 2000)]
    public void Pieces_GiveTheSameAsReadingTheWholeGuide(string file, int batch)
    {
        var whole = XmltvImportReader.Read("g", File.ReadAllText(Fixture(file)));
        var (channels, unusable) = GuideChannelBuilder.Build(whole.Catalogue);

        using var stream = File.OpenRead(Fixture(file));
        var guide = GuideStreamReader.Read(stream, null, CancellationToken.None, batch);

        Assert.AreEqual(whole.Stats, guide.Stats);
        Assert.AreEqual(unusable, guide.UnusableProgrammes);
        Assert.AreEqual(Describe(channels), Describe(guide.Channels));
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2000)]
    public void RepeatedTitles_CountEachChannelOnce(int batch)
    {
        var xml = "<tv>" + string.Concat(new[] { ("a", "Paid Programming"), ("a", "PAID Programming"), ("b", "Paid Programming"), ("b", "Once") }
            .Select(static (p, i) => $"<programme start=\"202610150{i}0000 +0000\" stop=\"202610150{i}3000 +0000\" channel=\"{p.Item1}\"><title>{p.Item2}</title></programme>")) + "</tv>";

        Assert.AreEqual(new TitleCount("Paid Programming", 2, 3), Read(xml, batch).RepeatedTitles.Single());
    }

    [TestMethod]
    public void SpecialCharacters_SurviveTheSplit()
    {
        var guide = Read("""<tv><channel id="a&amp;e"><display-name>A&amp;E &lt;East&gt; Ünï</display-name></channel></tv>""");

        Assert.AreEqual(("a&e", "A&E <East> Ünï"), (guide.Channels.Single().XmltvChannelId, guide.Channels.Single().Name));
    }

    [TestMethod]
    public void Cancel_Stops()
    {
        using var stream = File.OpenRead(Fixture("guide-small.xml"));

        Assert.ThrowsExactly<OperationCanceledException>(() => GuideStreamReader.Read(stream, null, new CancellationToken(true), 1));
    }

    /// <summary>How real guides write the marks.</summary>
    [TestMethod]
    [DataRow("Football Night in America  ᴸᶦᵛᵉ", "Football Night in America")]
    [DataRow("Today  ᴺᵉʷ", "Today")]
    public void RaisedMarks_DoNotChangeTheFingerprint(string marked, string plain) =>
        Assert.AreEqual(TitleFingerprint.Of(plain), TitleFingerprint.Of(marked));
}
