using M3UAnalyzer.Analysis.Naming;
using M3UAnalyzer.Domain.Catalog;

namespace M3UAnalyzer.Analysis.Tests.Naming;

[TestClass]
public sealed class NameAnalyzerTests
{
    private static string Describe(NameAnalysis a) =>
        $"base='{a.BaseKey}' prefix={a.Prefix ?? "-"} q={a.Quality} shift={(a.TimeShiftHours?.ToString() ?? "-")} feed={a.Feed ?? "-"} regions=[{string.Join(",", a.RegionTags)}] tags=[{string.Join(",", a.Tags)}]";

    [TestMethod]
    [DataRow("US: CNN HD", "base='cnn' prefix=US q=HD shift=- feed=- regions=[] tags=[]")]
    [DataRow("|UK| Sky Sports Main Event FHD", "base='sky sports main event' prefix=UK q=FHD shift=- feed=- regions=[] tags=[]")]
    [DataRow("UK| Sky News", "base='sky news' prefix=UK q=Unknown shift=- feed=- regions=[] tags=[]")]
    [DataRow("HBO East", "base='hbo' prefix=- q=Unknown shift=- feed=EAST regions=[] tags=[]")]
    [DataRow("HBO West HD", "base='hbo' prefix=- q=HD shift=- feed=WEST regions=[] tags=[]")]
    [DataRow("Channel 4 +1", "base='channel 4' prefix=- q=Unknown shift=1 feed=- regions=[] tags=[]")]
    [DataRow("ESPN 4K", "base='espn' prefix=- q=UHD shift=- feed=- regions=[] tags=[]")]
    [DataRow("ESPN UHD HEVC", "base='espn' prefix=- q=UHD shift=- feed=- regions=[] tags=[hevc]")]
    [DataRow("BBC One (Backup)", "base='bbc one' prefix=- q=Unknown shift=- feed=- regions=[] tags=[backup]")]
    [DataRow("CNN", "base='cnn' prefix=- q=Unknown shift=- feed=- regions=[] tags=[]")]
    [DataRow("", "base='' prefix=- q=Unknown shift=- feed=- regions=[] tags=[]")]
    [DataRow("4K", "base='' prefix=- q=UHD shift=- feed=- regions=[] tags=[]")]
    [DataRow("Fox Sports 1", "base='fox sports 1' prefix=- q=Unknown shift=- feed=- regions=[] tags=[]")]
    [DataRow("Discovery Channel ᴴᴰ", "base='discovery channel' prefix=- q=HD shift=- feed=- regions=[] tags=[]")]
    [DataRow("NBC 1080p", "base='nbc' prefix=- q=FHD shift=- feed=- regions=[] tags=[]")]
    [DataRow("Movies 24/7", "base='movies 24 7' prefix=- q=Unknown shift=- feed=- regions=[] tags=[]")]
    [DataRow("TSN 1 CA", "base='tsn 1' prefix=- q=Unknown shift=- feed=- regions=[CA] tags=[]")]
    [DataRow("|EN| VIP ★ Premier League 1", "base='premier league 1' prefix=EN q=Unknown shift=- feed=- regions=[] tags=[vip]")]
    [DataRow("BBC: News", "base='bbc news' prefix=- q=Unknown shift=- feed=- regions=[] tags=[]")]
    [DataRow("ESPN: College", "base='espn college' prefix=- q=Unknown shift=- feed=- regions=[] tags=[]")]
    [DataRow("CA - TSN 2", "base='tsn 2' prefix=CA q=Unknown shift=- feed=- regions=[] tags=[]")]
    [DataRow("Sky Cinema [Multi-Audio] SD", "base='sky cinema' prefix=- q=SD shift=- feed=- regions=[] tags=[multi-audio]")]
    [DataRow("US", "base='us' prefix=- q=Unknown shift=- feed=- regions=[] tags=[]")]
    [DataRow("AMC +2 East", "base='amc' prefix=- q=Unknown shift=2 feed=EAST regions=[] tags=[]")]
    [DataRow("Canal+ HD", "base='canal' prefix=- q=HD shift=- feed=- regions=[] tags=[]")]
    [DataRow("Nat Geo Wild US UK", "base='nat geo wild' prefix=- q=Unknown shift=- feed=- regions=[US,UK] tags=[]")]
    [DataRow("  TF1   ", "base='tf1' prefix=- q=Unknown shift=- feed=- regions=[] tags=[]")]
    [DataRow("Das Erste ᵁᴴᴰ", "base='das erste' prefix=- q=UHD shift=- feed=- regions=[] tags=[]")]
    public void Analyze_ExtractsVariantAttributes(string name, string expected)
    {
        Assert.AreEqual(expected, Describe(NameAnalyzer.Analyze(name)));
    }

    [TestMethod]
    public void Analyze_Null_IsEmpty()
    {
        Assert.AreEqual("base='' prefix=- q=Unknown shift=- feed=- regions=[] tags=[]", Describe(NameAnalyzer.Analyze(null)));
    }

    [TestMethod]
    public void Analyze_StampsRulesVersion()
    {
        Assert.AreEqual(1, NameAnalyzer.Analyze("CNN").RulesVersion);
        Assert.AreEqual(NameAnalyzer.Analyze("CNN").RulesVersion, typeof(NameAnalyzer).GetField("RulesVersion")!.GetRawConstantValue());
    }

    [TestMethod]
    public void VariantsOfOneChannel_ShareTheBaseKey()
    {
        var keys = new[] { "US: CNN HD", "CNN", "CNN 4K", "CNN (Backup)" }.Select(static n => NameAnalyzer.Analyze(n).BaseKey).Distinct().ToArray();

        CollectionAssert.AreEqual(new[] { "cnn" }, keys);
    }
}
