using System.Buffers.Binary;

namespace M3UAnalyzer.Domain.Epg;

/// <summary>
/// Packs the programmes of one channel into 12 bytes each: start (4, seconds since 1970), length (3, seconds),
/// marks (1), title fingerprint (4). All little-endian. Stored in the database: never change the layout.
/// </summary>
public static class ProgrammePack
{
    public const int BytesPerProgramme = 12;
    private const int MaxLengthSeconds = 0xFFFFFF;
    private const byte DescriptionMark = 1;

    public static bool CanPack(DateTimeOffset startUtc, DateTimeOffset stopUtc)
    {
        var start = startUtc.ToUnixTimeSeconds();
        var length = stopUtc.ToUnixTimeSeconds() - start;
        return start is >= 0 and <= uint.MaxValue && length is > 0 and <= MaxLengthSeconds;
    }

    public static byte[] Pack(IReadOnlyList<GuideProgramme> programmes)
    {
        ArgumentNullException.ThrowIfNull(programmes);
        var bytes = new byte[programmes.Count * BytesPerProgramme];
        for (var i = 0; i < programmes.Count; i++)
        {
            var programme = programmes[i];
            if (!CanPack(programme.StartUtc, programme.StopUtc))
            {
                throw new ArgumentException("A programme has times that cannot be stored.", nameof(programmes));
            }

            var target = bytes.AsSpan(i * BytesPerProgramme, BytesPerProgramme);
            var start = programme.StartUtc.ToUnixTimeSeconds();
            var length = (uint)(programme.StopUtc.ToUnixTimeSeconds() - start);
            BinaryPrimitives.WriteUInt32LittleEndian(target, (uint)start);
            // The length fills the low three bytes and the marks the high one.
            BinaryPrimitives.WriteUInt32LittleEndian(target[4..], length | ((uint)(programme.HasDescription ? DescriptionMark : 0) << 24));
            BinaryPrimitives.WriteUInt32LittleEndian(target[8..], programme.Title);
        }

        return bytes;
    }

    public static IReadOnlyList<GuideProgramme> Unpack(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        if (bytes.Length % BytesPerProgramme != 0)
        {
            throw new ArgumentException("The stored programmes are damaged.", nameof(bytes));
        }

        var programmes = new GuideProgramme[bytes.Length / BytesPerProgramme];
        for (var i = 0; i < programmes.Length; i++)
        {
            var source = bytes.AsSpan(i * BytesPerProgramme, BytesPerProgramme);
            var start = DateTimeOffset.FromUnixTimeSeconds(BinaryPrimitives.ReadUInt32LittleEndian(source));
            var lengthAndMarks = BinaryPrimitives.ReadUInt32LittleEndian(source[4..]);
            programmes[i] = new GuideProgramme(
                start,
                start.AddSeconds(lengthAndMarks & MaxLengthSeconds),
                BinaryPrimitives.ReadUInt32LittleEndian(source[8..]),
                ((lengthAndMarks >> 24) & DescriptionMark) != 0);
        }

        return programmes;
    }
}
