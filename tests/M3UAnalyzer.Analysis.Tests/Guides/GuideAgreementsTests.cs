using M3UAnalyzer.Analysis.Guides;
using M3UAnalyzer.Domain.Epg;

namespace M3UAnalyzer.Analysis.Tests.Guides;

[TestClass]
public sealed class GuideAgreementsTests
{
    private static readonly DateTimeOffset At = new(2026, 10, 15, 10, 0, 0, TimeSpan.Zero);

    /// <summary>Two days of programmes of uneven length with different titles, moved by some hours.</summary>
    private static GuideChannelData Schedule(double later = 0, int firstTitle = 0, Func<int, string>? title = null, double from = -14, double until = 50)
    {
        var random = new Random(3);
        var programmes = new List<GuideProgramme>();
        var time = At.AddHours(-14);
        for (var i = 0; time < At.AddHours(50); i++)
        {
            var stop = time.AddMinutes(30 * random.Next(1, 5));
            if (time >= At.AddHours(from) && stop <= At.AddHours(until))
            {
                programmes.Add(new GuideProgramme(time.AddHours(later), stop.AddHours(later), TitleFingerprint.Of(title?.Invoke(i) ?? $"Show {i + firstTitle}"), false));
            }

            time = stop;
        }

        return new GuideChannelData("id", "Orbit", true, programmes);
    }

    [TestMethod]
    public void SameListings_Agree() =>
        Assert.AreEqual(new GuideAgreement(GuideAgreementKind.Agree, 1, TimeSpan.Zero), GuideAgreements.Measure(Schedule(), Schedule(), At));

    [TestMethod]
    [DataRow(5.0)]
    [DataRow(-5.0)]
    [DataRow(0.5)]
    [DataRow(12.0)]
    [DataRow(-12.0)]
    public void MovedListings_ShowHowFar(double hours)
    {
        var agreement = GuideAgreements.Measure(Schedule(), Schedule(hours), At);

        Assert.AreEqual((GuideAgreementKind.Shifted, TimeSpan.FromHours(hours)), (agreement.Kind, agreement.Shift));
        Assert.AreEqual(1, agreement.Share, 0.001);
    }

    [TestMethod]
    public void TheShift_IsSeenFromTheFirstGuide()
    {
        var agreement = GuideAgreements.Measure(Schedule(5), Schedule(), At);

        Assert.AreEqual(TimeSpan.FromHours(-5), agreement.Shift);
    }

    [TestMethod]
    public void OtherTitles_AreDifferent() =>
        Assert.AreEqual(GuideAgreementKind.Different, GuideAgreements.Measure(Schedule(), Schedule(firstTitle: 1000), At).Kind);

    [TestMethod]
    public void HalfTheTitles_IsPartly() =>
        Assert.AreEqual(GuideAgreementKind.Partly, GuideAgreements.Measure(Schedule(), Schedule(title: static i => i % 2 == 0 ? $"Show {i}" : $"Other {i}"), At).Kind);

    [TestMethod]
    public void TooLittleSharedTime_SaysNothing() =>
        Assert.AreEqual(GuideAgreementKind.TooLittle, GuideAgreements.Measure(Schedule(until: 3), Schedule(firstTitle: 1000), At).Kind);

    [TestMethod]
    public void Filler_IsNotAgreement() =>
        Assert.AreEqual(GuideAgreementKind.TooLittle, GuideAgreements.Measure(Schedule(title: static _ => "To Be Announced"), Schedule(title: static _ => "To Be Announced"), At).Kind);

    [TestMethod]
    public void OneShowAllDay_IsNotAShift() =>
        Assert.AreEqual(GuideAgreementKind.Agree, GuideAgreements.Measure(Schedule(title: static _ => "Paid Programming"), Schedule(4, title: static _ => "Paid Programming"), At).Kind);
}
