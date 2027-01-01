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
    public void ReadsAllThreeKinds_AndSkipsDisabledOnes()
    {
        var file = Path.Combine(_directory, "list.m3u");
        var result = Load($"""
            # my providers
            [source]
            name = Provider A
            type = xtream
            url = http://example.invalid:8080
            username = alice
            password = "s3cret=#;%x%"
            series = false

            [SOURCE]
            Name=Provider B
            Type=M3U
            url=http://192.0.2.5/get.php?username=alice&password=s3cret
            local=yes

            ; switched off, and unfinished: not checked
            [source]
            name=Provider C
            enabled=false

            [source]
            name=Saved list
            type=file
            file={file}
            enabled=true
            """);

        Assert.AreEqual(0, result.Problems.Count, string.Join("; ", result.Problems));
        CollectionAssert.AreEqual(new[] { "Provider A", "Provider B", "Saved list" }, result.Connections.Select(static c => c.Name).ToArray());
        Assert.AreEqual(new XtreamCredentials("http://example.invalid:8080", "alice", "s3cret=#;%x%"), result.Connections[0].Xtream);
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
            [source]
            name=A
            type=xtream
            url=s3cret-host
            username=alice
            password=s3cret
            [source]
            name=B
            type=s3cret
            [source]
            name=C
            type=m3u
            url=http://example.invalid
            pasword=s3cret
            s3cret
            [source]
            name=c
            type=m3u
            url=http://example.invalid
            [source]
            name=D
            type=m3u
            url=http://example.invalid
            enabled=s3cret
            """);

        Assert.AreEqual("C", result.Connections.Single().Name);
        CollectionAssert.AreEqual(
            new[]
            {
                "Line 14: not a setting this app knows.",
                "Line 15: not a setting this app knows.",
                "Source at line 1: Server URL must be a full http or https address.",
                "Source at line 7: type must be xtream, m3u or file.",
                "Source at line 16: another source already uses this name.",
                "Source at line 20: enabled, local, vod and series must be true or false.",
            },
            result.Problems.ToArray());
    }

    [TestMethod]
    public void OldNumberedFormat_SaysWhatToDo()
    {
        var result = Load("""
            SOURCE1_NAME=A
            SOURCE1_PASSWORD=s3cret
            """);

        Assert.AreEqual("Line 1: start each source with a [source] line.", result.Problems.Single());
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
