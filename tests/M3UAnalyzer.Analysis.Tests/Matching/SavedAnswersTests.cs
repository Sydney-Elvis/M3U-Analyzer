using M3UAnalyzer.Analysis.Matching;
using M3UAnalyzer.Domain.Catalog;

namespace M3UAnalyzer.Analysis.Tests.Matching;

[TestClass]
public sealed class SavedAnswersTests
{
    private const string FormerKids = "live|AR|orbitkids||";
    private const string Other = "live|US|harbortv||";

    private static IReadOnlyList<Work> Works(params (string Group, string Name)[] entries) =>
        WorkBuilder.Build(entries.Select(static entry => new MatchInput(1, ContentType.Live, entry.Name, entry.Group, null)).ToList()).Works;

    private static readonly IReadOnlyList<Work> Harbor = Works(("USA", "Harbor TV"));

    [TestMethod]
    public void Answer_FollowsAChannelWhoseCountryIsReadBetter()
    {
        var works = Works(("AR | Kids", "AR: Orbit Kids"));
        Assert.AreEqual("live||orbitkids||", works[0].Key);

        foreach (var confirmed in new[] { true, false })
        {
            Assert.AreEqual(new MatchDecision(works[0].Key, Other, confirmed), SavedAnswers.Translate(works, Harbor, [new(FormerKids, Other, confirmed)]).Single());
            Assert.AreEqual(new MatchDecision(Other, works[0].Key, confirmed), SavedAnswers.Translate(Harbor, works, [new(Other, FormerKids, confirmed)]).Single());
        }
    }

    [TestMethod]
    public void Answer_IsNotGivenToAnotherChannel()
    {
        // The US channel the answer was about is gone; the one with the same name in the UK is not it.
        var gone = new MatchDecision("live|US|orbitkids||", Other, true);
        Assert.AreEqual(gone, SavedAnswers.Translate(Works(("UK | Kids", "Orbit Kids")), Harbor, [gone]).Single());

        // Two channels had this key, so it says nothing about either.
        var split = new MatchDecision("live||orbitkids||", Other, true);
        Assert.AreEqual(split, SavedAnswers.Translate(Works(("Hungary", "Orbit Kids"), ("Japan", "Orbit Kids")), Harbor, [split]).Single());
    }

    [TestMethod]
    public void NewerAnswer_GoesFirst_AndOldOnesThatDisagreeSayNothing()
    {
        var works = Works(("AR | Kids", "AR: Orbit Kids"), ("AR | Kids", "Orbit Kids"));
        var key = works.Single().Key;
        var old = new MatchDecision(FormerKids, Other, true);
        var today = new MatchDecision(key, Other, false);
        CollectionAssert.AreEqual(new[] { old, today }, SavedAnswers.Translate(works, Harbor, [old, today]).ToArray());

        var merged = Works(("Hungary", "Orbit Kids"), ("Hungary", "SE | Orbit Kids"));
        MatchDecision[] disagree = [new("live||orbitkids||", Other, true), new("live|SE|orbitkids||", Other, false)];
        CollectionAssert.AreEqual(disagree, SavedAnswers.Translate(merged, Harbor, disagree).ToArray());
    }
}
