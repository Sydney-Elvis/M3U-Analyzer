using M3UAnalyzer.Analysis.Guides;
using M3UAnalyzer.Domain.Epg;
using M3Undle.Core.Epg;

namespace M3UAnalyzer.Analysis.Tests.Guides;

[TestClass]
public sealed class GuideRaterTests
{
    private static readonly DateTimeOffset At = new(2026, 10, 15, 10, 0, 0, TimeSpan.Zero);

    /// <summary>"from-to title" in hours after <see cref="At"/>, separated by commas.</summary>
    private static ChannelGuideRating Rate(string listings, string name = "Orbit News") => GuideRater.Rate(
        new GuideChannelData("id", name, true, listings.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(static text =>
        {
            var parts = text.Trim().Split(' ', 2);
            var times = parts[0].Split("..").Select(static hour => double.Parse(hour, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            return new GuideProgramme(At.AddHours(times[0]), At.AddHours(times[1]), TitleFingerprint.Of(parts[1]), false);
        }).ToList()),
        At);

    [TestMethod]
    [DataRow("-1..12 Show, 12..24 Film", GuideRating.Full)]
    [DataRow("0.5..12 Show, 12.5..23.5 Film", GuideRating.Full, DisplayName = "gaps of exactly 30 minutes are allowed")]
    [DataRow("0..12 Show, 12.6..24 Film", GuideRating.Partial)]
    [DataRow("0..20 Show", GuideRating.Partial, DisplayName = "ends too early")]
    [DataRow("30..32 Show", GuideRating.Partial, DisplayName = "only after the window")]
    [DataRow("0..24 Paid Programming", GuideRating.Full, DisplayName = "it is what the channel shows")]
    [DataRow("0..12 Show, 12..14 No Game Today, 14..24 Film", GuideRating.Partial, DisplayName = "filler is a gap")]
    [DataRow("-9..-8 Show, 0..24 To be announced", GuideRating.FillerOnly)]
    [DataRow("0..24 ORBIT NEWS", GuideRating.FillerOnly, DisplayName = "only the channel's name")]
    [DataRow("0..24 ---", GuideRating.FillerOnly)]
    [DataRow("-3..-1 Show, -1..0 Film", GuideRating.OutOfDate)]
    [DataRow("", GuideRating.NoListings)]
    public void Rating_FollowsThePlan(string listings, GuideRating expected) => Assert.AreEqual(expected, Rate(listings).Rating);

    [TestMethod]
    public void GapsAndOverlaps_AreFound()
    {
        var rating = Rate("0..4 One, 6..9 Two, 8..12 Three, 12..40 Four");

        Assert.AreEqual(new GuidePeriod(At.AddHours(4), At.AddHours(6)), rating.Gaps.Single());
        Assert.AreEqual(new GuidePeriod(At.AddHours(8), At.AddHours(9)), rating.Overlaps.Single());
        Assert.AreEqual(TimeSpan.FromHours(22), rating.Covered);
        Assert.AreEqual(At.AddHours(40), rating.ReachesUtc);
    }

    [TestMethod]
    public void Full_AgreesWithCore()
    {
        var random = new Random(5);
        var full = 0;
        for (var round = 0; round < 3000; round++)
        {
            var programmes = new List<GuideProgramme>();
            for (var time = At.AddMinutes(random.Next(-90, 45)); time < At.AddHours(random.Next(20, 27)); time = time.AddMinutes(random.Next(-10, 33)))
            {
                var start = time;
                time = time.AddMinutes(random.Next(30, 240));
                programmes.Add(new GuideProgramme(start, time, 7, false));
            }

            var ours = GuideRater.Rate(new GuideChannelData("id", "Name", true, programmes), At).Rating == GuideRating.Full;
            var core = EpgWindowCoverageAnalyzer.HasUsableCoverage(programmes.Select(static p => new EpgInterval(p.StartUtc, p.StopUtc)), At, GuideRater.Window, GuideRater.MaxGap);
            Assert.AreEqual(core, ours, $"round {round}");
            full += ours ? 1 : 0;
        }

        Assert.IsTrue(full is > 300 and < 2700, $"both outcomes must be tried often: {full}");
    }
}
