using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace M3UAnalyzer.Domain.Epg;

/// <summary>
/// A short number that stands for a programme title, so guides can be compared without storing titles.
/// Stored in the database: any change to the rules needs a new <see cref="Version"/> and a new import.
/// </summary>
public static partial class TitleFingerprint
{
    public const int Version = 1;

    /// <summary>The fingerprint of a title without any letter or digit.</summary>
    public const uint Nothing = 0;

    /// <summary>Ignores case, accents, punctuation, spaces, and marks such as "(New)" or a raised "Live".</summary>
    public static uint Of(string? title)
    {
        var text = new StringBuilder();
        foreach (var character in MarkPattern().Replace(title ?? string.Empty, " ").Normalize(NormalizationForm.FormD))
        {
            if (char.IsLetterOrDigit(character) && !IsRaised(character))
            {
                text.Append(char.ToLowerInvariant(character));
            }
        }

        if (text.Length == 0)
        {
            return Nothing;
        }

        var hash = BinaryPrimitives.ReadUInt32LittleEndian(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
        return hash == Nothing ? 1 : hash;
    }

    /// <summary>Raised and lowered letters, which guides use for "New" and "Live".</summary>
    private static bool IsRaised(char character) =>
        character is (>= '\u02B0' and <= '\u02FF') or (>= '\u1D2C' and <= '\u1D6A') or (>= '\u1D78' and <= '\u1DBF') or (>= '\u2070' and <= '\u209F')
        && CharUnicodeInfo.GetUnicodeCategory(character) is UnicodeCategory.ModifierLetter;

    [GeneratedRegex(@"[\(\[]\s*(?:new|live|repeat|hd)\s*[\)\]]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MarkPattern();
}
