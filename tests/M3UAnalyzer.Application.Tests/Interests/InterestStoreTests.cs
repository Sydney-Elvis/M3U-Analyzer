using M3UAnalyzer.Analysis.Interests;
using M3UAnalyzer.Application.Interests;

namespace M3UAnalyzer.Application.Tests.Interests;

[TestClass]
public sealed class InterestStoreTests
{
    private string _folder = string.Empty;

    private string File => Path.Combine(_folder, "interests.json");

    private static PickSet Set(params string[] picks) => new(picks.Select(static text => Pick.Parse(text)!));

    private InterestStore Open() => new(new AppPaths(_folder));

    private static string Show(InterestStore store) => string.Join(',', store.Current.Picks);

    [TestInitialize]
    public void CreateFolder() => _folder = Directory.CreateTempSubdirectory("m3ua-interests-").FullName;

    [TestCleanup]
    public void DeleteFolder() => Directory.Delete(_folder, recursive: true);

    [TestMethod]
    public void FirstStart_HasNoPicks_AndWritesNothing()
    {
        var store = Open();
        Assert.IsTrue(store.Current.IsEmpty);
        Assert.IsNull(store.Problem);
        Assert.AreEqual(0, Directory.GetFiles(_folder).Length);
    }

    [TestMethod]
    public void Picks_AreKept_AndAnnounced()
    {
        var store = Open();
        var announced = 0;
        store.Changed += (_, _) => announced++;
        store.Save(Set("country:US", "language:it"));

        Assert.AreEqual((1, "country:US,language:it"), (announced, Show(store)));
        Assert.AreEqual("country:US,language:it", Show(Open()));
        CollectionAssert.AreEqual(new[] { File }, Directory.GetFiles(_folder), "no draft is left behind");
    }

    [TestMethod]
    [DataRow("not json")]
    [DataRow("")]
    [DataRow("{}")]
    [DataRow("""{"Version":1,"Picks":"US"}""")]
    public void DamagedFile_IsReported_AndKeptWhenNewPicksAreSaved(string text)
    {
        System.IO.File.WriteAllText(File, text);
        var store = Open();
        Assert.IsNotNull(store.Problem);
        Assert.IsTrue(store.Current.IsEmpty);
        Assert.AreEqual(text, System.IO.File.ReadAllText(File));

        store.Save(Set("language:it"));
        Assert.IsNull(store.Problem);
        Assert.AreEqual(text, System.IO.File.ReadAllText(File + ".damaged"));
        Assert.AreEqual("language:it", Show(Open()));
    }

    [TestMethod]
    public void PickOfANewerVersion_IsIgnored_ButNotLost()
    {
        System.IO.File.WriteAllText(File, """{"Version":2,"Picks":["language:it","planet:mars"]}""");
        var store = Open();
        Assert.AreEqual("language:it", Show(store));

        store.Save(Set("country:US"));
        StringAssert.Contains(System.IO.File.ReadAllText(File), "planet:mars");
    }
}
