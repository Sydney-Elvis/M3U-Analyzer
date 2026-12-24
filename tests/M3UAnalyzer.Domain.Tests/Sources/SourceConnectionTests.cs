using M3UAnalyzer.Domain.Sources;

namespace M3UAnalyzer.Domain.Tests.Sources;

[TestClass]
public sealed class SourceConnectionTests
{
    [TestMethod]
    [DataRow("http://example.invalid/get.php?username=alice&password=s3cret", "http://example.invalid")]
    [DataRow("https://alice:s3cret@example.invalid:8443/playlist/s3cret/m3u", "https://example.invalid:8443")]
    [DataRow("http://example.invalid:8080/s3cret", "http://example.invalid:8080")]
    public void PlaylistUrl_ShowsOnlyTheHost(string url, string expected)
    {
        var connection = SourceConnection.ForPlaylistUrl("  Provider A ", url);

        Assert.AreEqual("Provider A", connection.Name);
        Assert.AreEqual(SourceKind.M3uUrl, connection.Kind);
        Assert.AreEqual(url, connection.Location);
        Assert.AreEqual(expected, connection.DisplayLocation);
        Assert.IsFalse(connection.AllowPrivateNetwork);
    }

    [TestMethod]
    public void Xtream_NormalizesTheLogin()
    {
        var connection = SourceConnection.ForXtream("A", " http://example.invalid:8080/ ", " alice ", "s3cret ", includeSeries: false);

        Assert.AreEqual(new XtreamCredentials("http://example.invalid:8080", "alice", "s3cret "), connection.Xtream);
        Assert.AreEqual("http://example.invalid:8080", connection.DisplayLocation);
        Assert.IsTrue(connection.IncludeVod);
        Assert.IsFalse(connection.IncludeSeries);
    }

    [TestMethod]
    public void File_ShowsOnlyTheFileName()
    {
        var path = Path.Combine(Path.GetTempPath(), "alice", "list.m3u");

        var connection = SourceConnection.ForPlaylistFile("A", path);

        Assert.AreEqual(path, connection.Location);
        Assert.AreEqual("list.m3u", connection.DisplayLocation);
    }

    [TestMethod]
    public void ToString_NeverShowsSecrets()
    {
        var text = SourceConnection.ForXtream("A", "http://example.invalid", "alice", "s3cret").ToString()
            + SourceConnection.ForPlaylistUrl("A", "http://example.invalid/get.php?username=alice&password=s3cret");

        Assert.IsFalse(text.Contains("alice", StringComparison.Ordinal), text);
        Assert.IsFalse(text.Contains("s3cret", StringComparison.Ordinal), text);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("   ")]
    [DataRow("ftp://alice:s3cret@example.invalid/list.m3u")]
    [DataRow("example.invalid/s3cret")]
    public void BadPlaylistUrl_IsRejected_WithoutRepeatingIt(string? url)
    {
        var ex = Assert.ThrowsExactly<SourceValidationException>(() => SourceConnection.ForPlaylistUrl("A", url));

        Assert.IsFalse(ex.Message.Contains("s3cret", StringComparison.Ordinal));
    }

    [TestMethod]
    [DataRow("http://example.invalid?x=1", "alice", "s3cret")]
    [DataRow("http://u:p@example.invalid", "alice", "s3cret")]
    [DataRow("http://example.invalid", "", "s3cret")]
    [DataRow("http://example.invalid", "alice", " ")]
    [DataRow("example.invalid", "alice", "s3cret")]
    public void BadXtreamLogin_IsRejected(string url, string username, string password)
    {
        Assert.ThrowsExactly<SourceValidationException>(() => SourceConnection.ForXtream("A", url, username, password));
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("list.m3u")]
    public void RelativeOrMissingFile_IsRejected(string? path)
    {
        Assert.ThrowsExactly<SourceValidationException>(() => SourceConnection.ForPlaylistFile("A", path));
    }

    [TestMethod]
    public void Name_MustBe1To100Characters()
    {
        Assert.ThrowsExactly<SourceValidationException>(() => SourceConnection.ForPlaylistUrl(" ", "http://example.invalid"));
        Assert.ThrowsExactly<SourceValidationException>(() => SourceConnection.ForPlaylistUrl(new string('n', 101), "http://example.invalid"));
        Assert.AreEqual(100, SourceConnection.ForPlaylistUrl(new string('n', 100), "http://example.invalid").Name.Length);
    }
}
