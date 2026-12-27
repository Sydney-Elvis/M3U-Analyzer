using System.Globalization;
using System.Text;

namespace M3UAnalyzer.Analysis.Matching;

internal static class NameText
{
    /// <summary>
    /// Lower case, no accents, "&amp;" as "and", punctuation and spaces removed. A space between two digits stays,
    /// so "1 2" never becomes "12". '+' stays, so "Plus+" and time shifts remain different names.
    /// </summary>
    public static string Key(string text)
    {
        var builder = new StringBuilder(text.Length);
        var gap = false;
        foreach (var character in text.Replace("&", " and ", StringComparison.Ordinal).Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark && builder.Length > 0 && builder[^1] < 128)
            {
                continue;
            }

            if (char.IsLetterOrDigit(character) || character == '+' || CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark)
            {
                if (gap && builder.Length > 0 && char.IsDigit(builder[^1]) && char.IsDigit(character))
                {
                    builder.Append(' ');
                }

                builder.Append(char.ToLowerInvariant(character));
                gap = false;
            }
            else
            {
                gap = true;
            }
        }

        return builder.ToString().Normalize(NormalizationForm.FormC);
    }
}
