using M3UAnalyzer.Application.Connections;

namespace M3UAnalyzer.Application.Tests.Connections;

[TestClass]
public sealed class EnvGuideTests
{
    private string _directory = null!;

    [TestInitialize]
    public void Setup() => _directory = Directory.CreateTempSubdirectory("m3ua-env-guide-").FullName;

    [TestCleanup]
    public void Cleanup() => Directory.Delete(_directory, recursive: true);

    [TestMethod]
    public void ReadsGuides_AndReportsBadOnes()
    {
        var file = Path.Combine(_directory, "guide.xml");
        File.WriteAllText(Path.Combine(_directory, ".env"), $"""
            [source]
            name=A
            type=m3u
            url=http://example.invalid/list
            epg_url="http://example.invalid/guide?token=s3cret"
            [source]
            name=B
            type=m3u
            url=http://example.invalid/list
            epg_file={file}
            [source]
            name=C
            type=m3u
            url=http://example.invalid/list
            [source]
            name=D
            type=m3u
            url=http://example.invalid/list
            epg_url=s3cret
            """);

        var result = EnvConnectionReader.Load(_directory);

        CollectionAssert.AreEqual(
            new[] { "http://example.invalid/guide?token=s3cret", file, null },
            result.Connections.Select(static connection => connection.GuideLocation).ToArray());
        Assert.IsTrue(result.Connections[1].GuideIsFile);
        Assert.AreEqual("Source at line 15: Guide URL must be a full http or https address.", result.Problems.Single());
    }
}
