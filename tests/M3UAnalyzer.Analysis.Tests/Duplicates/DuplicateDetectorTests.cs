using M3UAnalyzer.Analysis.Duplicates;
using M3UAnalyzer.Analysis.Naming;
using M3UAnalyzer.Domain.Catalog;

namespace M3UAnalyzer.Analysis.Tests.Duplicates;

[TestClass]
public sealed class DuplicateDetectorTests
{
    private static DuplicateInput Item(long id, ContentType type, string title, string? key) => new(id, type, key, NameAnalyzer.Analyze(title));

    private static readonly DuplicateInput[] All =
    [
        Item(1, ContentType.Live, "US: CNN HD", "k1"), Item(2, ContentType.Live, "US: CNN HD", "k1"),
        Item(3, ContentType.Live, "CNN HD", "k3"), Item(4, ContentType.Live, "CNN HD", "k4"),
        Item(5, ContentType.Live, "HBO East", "k5"), Item(6, ContentType.Live, "HBO West", "k6"), Item(7, ContentType.Live, "HBO East HD", "k7"),
        Item(8, ContentType.Vod, "The Matrix (1999)", "k8"), Item(9, ContentType.Vod, "The Matrix (1999)", "k9"),
        Item(10, ContentType.Live, "", null), Item(11, ContentType.Live, "", null),
        Item(12, ContentType.Live, "ESPN", "k12"), Item(13, ContentType.Vod, "ESPN", "k12"),
    ];

    private static string Ids(IReadOnlyList<DuplicateGroup> groups) => string.Join(' ', groups.Select(static group => string.Join(',', group.ItemIds)));

    [TestMethod]
    public void Detect_SeparatesExactLikelyAndVariants()
    {
        var report = DuplicateDetector.Detect(All);

        Assert.AreEqual("1,2", Ids(report.ExactDuplicates));
        Assert.AreEqual("3,4 8,9", Ids(report.LikelyDuplicates));
        Assert.AreEqual("1,2,3,4 5,6,7", Ids(report.VariantFamilies));
        Assert.AreEqual("4 entries share the name 'cnn' in 2 variants (quality, feed, region or time shift).", report.VariantFamilies[0].Explanation);
        Assert.AreEqual("2 entries point to the same stream.", report.ExactDuplicates[0].Explanation);
    }
}
