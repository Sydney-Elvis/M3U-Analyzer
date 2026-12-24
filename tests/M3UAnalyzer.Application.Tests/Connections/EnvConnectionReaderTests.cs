using M3UAnalyzer.Application.Connections;
using M3UAnalyzer.Domain.Sources;

namespace M3UAnalyzer.Application.Tests.Connections;

[TestClass]
public sealed class EnvConnectionReaderTests
{
    private string _directory = null!;

    [TestInitialize]
    public void Setup() => _directory = Directory.CreateTempSubdirectory("m3ua-env-").FullName;

    [TestCleanup]
    public void Cleanup() => Directory.Delete(_directory, recursive: true);

    private EnvConnections Load(string text)
    {
        File.WriteAllText(Path.Combine(_directory, ".env"), text);
        return EnvConnectionReader.Load(_directory);
    }

    [TestMethod]
    public void NoFile_GivesNothing()
    {
        var result = EnvConnectionReader.Load(_directory);

        Assert.AreEqual(0, result.Connections.Count);
        Assert.AreEqual(0, result.Problems.Count);
    }

    [TestMethod]
    public void ReadsAllThreeKinds()
    {
        var file = Path.Combine(_directory, "list.m3u");
        var result = Load($"""
            # my providers
            SOURCE1_NAME=Provider A
            SOURCE1_TYPE=xtream
            SOURCE1_URL=http://example.invalid:8080
            SOURCE1_USERNAME=alice
            SOURCE1_PASSWORD="s3cret=#%x%"
            SOURCE1_SERIES=false

            source3_name=Provider B
            source3_type=M3U
            source3_url=http://192.0.2.5/get.php?username=alice&password=s3cret
            source3_local=yes
            SOURCE20_NAME=Saved list
            SOURCE20_TYPE=file
            SOURCE20_FILE={file}
            OTHER=ignored
            """);

        Assert.AreEqual(0, result.Problems.Count, string.Join("; ", result.Problems));
        CollectionAssert.AreEqual(new[] { "Provider A", "Provider B", "Saved list" }, result.Connections.Select(static c => c.Name).ToArray());
        Assert.AreEqual(new XtreamCredentials("http://example.invalid:8080", "alice", "s3cret=#%x%"), result.Connections[0].Xtream);
        Assert.IsTrue(result.Connections[0].IncludeVod);
        Assert.IsFalse(result.Connections[0].IncludeSeries);
        Assert.IsFalse(result.Connections[0].AllowPrivateNetwork);
        Assert.AreEqual("http://192.0.2.5/get.php?username=alice&password=s3cret", result.Connections[1].Location);
        Assert.IsTrue(result.Connections[1].AllowPrivateNetwork);
        Assert.AreEqual(file, result.Connections[2].Location);
    }

    [TestMethod]
    public void OneBadSource_IsReported_AndTheOthersStillLoad()
    {
        var result = Load("""
            SOURCE1_NAME=A
            SOURCE1_TYPE=xtream
            SOURCE1_URL=s3cret-host
            SOURCE1_USERNAME=alice
            SOURCE1_PASSWORD=s3cret
            SOURCE2_NAME=B
            SOURCE2_TYPE=s3cret
            SOURCE3_NAME=C
            SOURCE3_TYPE=m3u
            SOURCE3_URL=http://example.invalid
            SOURCE4_NAME=c
            SOURCE4_TYPE=m3u
            SOURCE4_URL=http://example.invalid
            SOURCE5_NAME=D
            SOURCE5_TYPE=m3u
            SOURCE5_URL=http://example.invalid
            SOURCE5_LOCAL=s3cret
            """);

        Assert.AreEqual("C", result.Connections.Single().Name);
        CollectionAssert.AreEqual(
            new[]
            {
                "SOURCE1_*: Server URL must be a full http or https address.",
                "SOURCE2_*: TYPE must be xtream, m3u or file.",
                "SOURCE4_NAME: another source already uses this name.",
                "SOURCE5_*: LOCAL, VOD and SERIES must be true or false.",
            },
            result.Problems.ToArray());
    }

    [TestMethod]
    public void SessionConnections_ForgetWhenRemoved()
    {
        var session = new SessionConnections();
        session.Set("id", SourceConnection.ForPlaylistUrl("A", "http://example.invalid"));

        Assert.IsTrue(session.TryGet("id", out var connection));
        Assert.AreEqual("A", connection.Name);
        Assert.IsTrue(session.Remove("id"));
        Assert.IsFalse(session.TryGet("id", out _));
    }
}
