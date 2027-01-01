using M3UAnalyzer.Domain.Epg;

namespace M3UAnalyzer.Domain.Tests.Epg;

[TestClass]
public sealed class TitleFingerprintTests
{
    [TestMethod]
    [DataRow("Evening News", "EVENING  NEWS!")]
    [DataRow("Evening News", "Evening News (New)")]
    [DataRow("Evening News", "[LIVE] Evening News")]
    [DataRow("Evening News", "Evening News ᴺᵉʷ")]
    [DataRow("Evening News", "Evening News ᴸᶦᵛᵉ")]
    [DataRow("Café Été", "Cafe Ete")]
    public void SameTitle_WrittenDifferently_IsEqual(string one, string other) =>
        Assert.AreEqual(TitleFingerprint.Of(one), TitleFingerprint.Of(other));

    [TestMethod]
    [DataRow("Evening News", "Morning News")]
    [DataRow("Part 1", "Part 2")]
    [DataRow("New Girl", "Girl")]
    [DataRow("Вечер", "Утро")]
    public void DifferentTitles_Differ(string one, string other) =>
        Assert.AreNotEqual(TitleFingerprint.Of(one), TitleFingerprint.Of(other));

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow(" --- ")]
    public void TitleWithoutLetters_IsNothing(string? title) => Assert.AreEqual(TitleFingerprint.Nothing, TitleFingerprint.Of(title));

    [TestMethod]
    public void Value_NeverChanges() => Assert.AreEqual(4088614695u, TitleFingerprint.Of("Evening News"));
}
