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
            SOURCE1_NAME=A
            SOURCE1_TYPE=m3u
            SOURCE1_URL=http://example.invalid/list
            SOURCE1_EPG_URL="http://example.invalid/guide?token=s3cret"
            SOURCE2_NAME=B
            SOURCE2_TYPE=m3u
            SOURCE2_URL=http://example.invalid/list
            SOURCE2_EPG_FILE={file}
            SOURCE3_NAME=C
            SOURCE3_TYPE=m3u
            SOURCE3_URL=http://example.invalid/list
            SOURCE4_NAME=D
            SOURCE4_TYPE=m3u
            SOURCE4_URL=http://example.invalid/list
            SOURCE4_EPG_URL=s3cret
            """);

        var result = EnvConnectionReader.Load(_directory);

        CollectionAssert.AreEqual(
            new[] { "http://example.invalid/guide?token=s3cret", file, null },
            result.Connections.Select(static connection => connection.GuideLocation).ToArray());
        Assert.IsTrue(result.Connections[1].GuideIsFile);
        Assert.AreEqual("SOURCE4_*: Guide URL must be a full http or https address.", result.Problems.Single());
    }
}
