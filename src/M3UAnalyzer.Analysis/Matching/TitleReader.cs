using System.Globalization;
using System.Text.RegularExpressions;
using M3UAnalyzer.Domain.Catalog;

namespace M3UAnalyzer.Analysis.Matching;

public sealed record TitleName(string Key, int? Year, string? Country, VideoQuality Quality);

/// <summary>Reads a movie or series title: "4K Name (2019)", "Name - 2019", "Name (2019) (US)".</summary>
public static partial class TitleReader
{
    public static TitleName Read(string? title)
    {
        var text = (title ?? string.Empty).Trim();
        var quality = VideoQuality.Unknown;
        while (EdgeQualityPattern().Match(text) is { Success: true } match && match.Length < text.Length)
        {
            var found = match.Value.Trim(' ', '[', ']', '(', ')', '|', '-').ToUpperInvariant() switch
            {
                "4K" or "UHD" or "2160P" => VideoQuality.UHD,
                "FHD" or "1080P" => VideoQuality.FHD,
                "HDR" => VideoQuality.Unknown,
                _ => VideoQuality.HD,
            };
            quality = found > quality ? found : quality;
            text = text.Remove(match.Index, match.Length).Trim();
        }

        int? year = null;
        string? country = null;
        while (true)
        {
            if (year is null && YearPattern().Match(text) is { Success: true, Index: > 0 } dated)
            {
                year = int.Parse(dated.Groups["y"].Value, CultureInfo.InvariantCulture);
                text = text[..dated.Index].Trim();
            }
            else if (country is null && CountryPattern().Match(text) is { Success: true, Index: > 0 } tagged
                && Countries.Code(tagged.Groups["c"].Value) is { } code)
            {
                country = code;
                text = text[..tagged.Index].Trim();
            }
            else
            {
                break;
            }
        }

        return new TitleName(NameText.Key(text), year, country, quality);
    }

    [GeneratedRegex(@"^\s*[\[\(]?(?:4K|UHD|2160P|FHD|1080P|HDR)[\]\)]?\s*[|\-]?\s+|\s+[\[\(]?(?:4K|UHD|2160P|FHD|1080P|720P|HDR)[\]\)]?\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex EdgeQualityPattern();

    [GeneratedRegex(@"(?:\(\s*(?<y>(?:19|20)[0-9]{2})\s*\)|\s-\s*(?<y>(?:19|20)[0-9]{2}))\s*$")]
    private static partial Regex YearPattern();

    [GeneratedRegex(@"\(\s*(?<c>[A-Z]{2,3})\s*\)\s*$")]
    private static partial Regex CountryPattern();
}
