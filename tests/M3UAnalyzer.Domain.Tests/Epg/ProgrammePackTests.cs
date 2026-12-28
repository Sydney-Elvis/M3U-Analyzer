using M3UAnalyzer.Domain.Epg;

namespace M3UAnalyzer.Domain.Tests.Epg;

[TestClass]
public sealed class ProgrammePackTests
{
    private static readonly DateTimeOffset Start = new(2026, 10, 15, 10, 0, 0, TimeSpan.Zero);

    [TestMethod]
    public void RoundTrip_KeepsEverything()
    {
        GuideProgramme[] programmes =
        [
            new(Start, Start.AddMinutes(30), 0, false),
            new(Start.AddMinutes(30), Start.AddMinutes(90).AddSeconds(1), uint.MaxValue, true),
            new(DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddSeconds(0xFFFFFF), 7, true),
        ];

        CollectionAssert.AreEqual(programmes, ProgrammePack.Unpack(ProgrammePack.Pack(programmes)).ToArray());
        Assert.AreEqual(0, ProgrammePack.Unpack(ProgrammePack.Pack([])).Count);
    }

    [TestMethod]
    public void Layout_NeverChanges() =>
        Assert.AreEqual("A0EFEE6B0807000104030201", Convert.ToHexString(ProgrammePack.Pack([new(DateTimeOffset.FromUnixTimeSeconds(0x6BEEEFA0), DateTimeOffset.FromUnixTimeSeconds(0x6BEEEFA0 + 1800), 0x01020304, true)])));

    [TestMethod]
    [DataRow(0)]
    [DataRow(-60)]
    [DataRow(0x1000000)]
    public void UnusableLength_IsRefused(int seconds)
    {
        Assert.IsFalse(ProgrammePack.CanPack(Start, Start.AddSeconds(seconds)));
        Assert.ThrowsExactly<ArgumentException>(() => ProgrammePack.Pack([new(Start, Start.AddSeconds(seconds), 1, false)]));
    }

    [TestMethod]
    public void StartOutsideTheRange_IsRefused()
    {
        Assert.IsFalse(ProgrammePack.CanPack(DateTimeOffset.UnixEpoch.AddSeconds(-1), Start));
        Assert.IsFalse(ProgrammePack.CanPack(new DateTimeOffset(2107, 1, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2107, 1, 1, 1, 0, 0, TimeSpan.Zero)));
    }

    [TestMethod]
    public void DamagedBytes_AreRefused() => Assert.ThrowsExactly<ArgumentException>(() => ProgrammePack.Unpack(new byte[13]));
}
