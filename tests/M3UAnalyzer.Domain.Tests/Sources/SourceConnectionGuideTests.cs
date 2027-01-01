using M3UAnalyzer.Domain.Sources;

namespace M3UAnalyzer.Domain.Tests.Sources;

[TestClass]
public sealed class SourceConnectionGuideTests
{
    private const string GuideUrl = "http://example.invalid/xmltv.php?username=alice&password=s3cret";

    private static SourceConnection Playlist() => SourceConnection.ForPlaylistUrl("A", "http://example.invalid/list", true);

    [TestMethod]
    public void NoGuide_ChangesNothing()
    {
        var connection = Playlist();

        Assert.AreSame(connection, connection.WithGuide(null, "  "));
        Assert.IsNull(connection.GuideLocation);
    }

    [TestMethod]
    public void GuideUrl_KeepsEverythingElse_AndStaysHidden()
    {
        var original = SourceConnection.ForXtream("A", "http://example.invalid:8080", "bob", "pw", includeVod: false, allowPrivateNetwork: true);

        var connection = original.WithGuide($" {GuideUrl} ", null);

        Assert.AreEqual(GuideUrl, connection.GuideLocation);
        Assert.IsFalse(connection.GuideIsFile);
        Assert.IsNull(original.GuideLocation);
        Assert.AreEqual(original.Name, connection.Name);
        Assert.AreEqual(original.Xtream, connection.Xtream);
        Assert.AreEqual(original.DisplayLocation, connection.DisplayLocation);
        Assert.IsFalse(connection.IncludeVod);
        Assert.IsTrue(connection.AllowPrivateNetwork);
        Assert.IsFalse(connection.ToString().Contains("s3cret", StringComparison.Ordinal));
    }

    [TestMethod]
    public void GuideFile_IsMarkedAsAFile()
    {
        var path = Path.Combine(Path.GetTempPath(), "guide.xml");

        var connection = Playlist().WithGuide("", path);

        Assert.AreEqual(path, connection.GuideLocation);
        Assert.IsTrue(connection.GuideIsFile);
    }

    [TestMethod]
    [DataRow("ftp://example.invalid/s3cret.xml", null, "Guide URL must be a full http or https address.")]
    [DataRow("s3cret", null, "Guide URL must be a full http or https address.")]
    [DataRow(null, "s3cret.xml", "Guide file must be a full path to a file.")]
    [DataRow("http://example.invalid/s3cret", "s3cret.xml", "Give a guide URL or a guide file, not both.")]
    public void BadGuide_IsRejected_WithoutRepeatingIt(string? url, string? file, string expected)
    {
        var exception = Assert.ThrowsExactly<SourceValidationException>(() => Playlist().WithGuide(url, file));

        Assert.AreEqual(expected, exception.Message);
    }
}
