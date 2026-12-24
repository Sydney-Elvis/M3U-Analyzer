using System.Globalization;
using System.Text.RegularExpressions;
using M3UAnalyzer.Domain.Catalog;
using M3Undle.Core.Epg;

namespace M3UAnalyzer.Analysis.Naming;

public static class NameAnalyzer
{
    public const int RulesVersion = 1;

    private static readonly HashSet<string> Regions = new(StringComparer.OrdinalIgnoreCase)
    {
        "US", "UK", "GB", "CA", "AU", "NZ", "IE", "DE", "AT", "CH", "FR", "BE", "NL", "LU", "ES", "PT", "IT", "GR", "TR", "PL", "CZ", "RO", "HU", "SE", "NO", "DK", "FI", "BR", "MX", "AR", "CO", "CL", "IN", "PK", "AE", "SA", "EG", "ZA", "EN", "LAT",
    };

    private static readonly Dictionary<string, VideoQuality> QualityTokens = new(StringComparer.OrdinalIgnoreCase)
    {
        ["SD"] = VideoQuality.SD,
        ["HD"] = VideoQuality.HD,
        ["720P"] = VideoQuality.HD,
        ["FHD"] = VideoQuality.FHD,
        ["1080P"] = VideoQuality.FHD,
        ["1080I"] = VideoQuality.FHD,
        ["UHD"] = VideoQuality.UHD,
        ["4K"] = VideoQuality.UHD,
        ["2160P"] = VideoQuality.UHD,
    };

    private static readonly HashSet<string> TagTokens = new(StringComparer.OrdinalIgnoreCase)
    {
        "HEVC", "H265", "H264", "50FPS", "60FPS", "VIP",
    };

    private static readonly HashSet<string> FeedTokens = new(StringComparer.OrdinalIgnoreCase)
    {
        "EAST", "WEST", "PACIFIC",
    };

    private static readonly Regex PrefixRegex = new(@"^\s*\|?\s*(?<p>[A-Za-z]{2,3})\s*(?:\||:|\s-\s)\s*", RegexOptions.Compiled);
    private static readonly Regex BracketRegex = new(@"[\[\(](?<t>[^\]\)]*)[\]\)]", RegexOptions.Compiled);
    private static readonly Regex NonTokenRegex = new(@"[^\p{L}\p{Nd}+]+", RegexOptions.Compiled);
    private static readonly Regex TimeShiftRegex = new(@"^\+([0-9]{1,2})$", RegexOptions.Compiled);

    public static NameAnalysis Analyze(string? name)
    {
        var s = (name ?? "").Trim().Replace("\u1D41\u1D34\u1D30", " UHD ", StringComparison.Ordinal).Replace("\u1D34\u1D30", " HD ", StringComparison.Ordinal);

        string? prefix = null;
        var prefixMatch = PrefixRegex.Match(s);
        if (prefixMatch.Success && Regions.Contains(prefixMatch.Groups["p"].Value))
        {
            prefix = prefixMatch.Groups["p"].Value.ToUpperInvariant();
            s = s.Remove(prefixMatch.Index, prefixMatch.Length);
        }

        var tags = new List<string>();
        s = BracketRegex.Replace(s, match =>
        {
            var t = match.Groups["t"].Value.Trim().ToLowerInvariant();
            if (t.Length > 0)
            {
                tags.Add(t);
            }

            return " ";
        });

        var tokens = new List<string>();
        foreach (var token in NonTokenRegex.Split(s))
        {
            if (token.Length > 0)
            {
                tokens.Add(token);
            }
        }

        var quality = VideoQuality.Unknown;
        int? timeShift = null;
        string? feed = null;
        var remaining = new List<string>(tokens.Count);
        foreach (var token in tokens)
        {
            if (QualityTokens.TryGetValue(token, out var q))
            {
                if (q > quality)
                {
                    quality = q;
                }

                continue;
            }

            if (TagTokens.Contains(token))
            {
                tags.Add(token.ToLowerInvariant());
                continue;
            }

            if (FeedTokens.Contains(token))
            {
                feed = token.ToUpperInvariant();
                continue;
            }

            var shiftMatch = TimeShiftRegex.Match(token);
            if (shiftMatch.Success)
            {
                timeShift = int.Parse(shiftMatch.Groups[1].Value, CultureInfo.InvariantCulture);
                continue;
            }

            remaining.Add(token);
        }

        var regionTags = new List<string>();
        while (remaining.Count > 1 && Regions.Contains(remaining[^1]))
        {
            regionTags.Insert(0, remaining[^1].ToUpperInvariant());
            remaining.RemoveAt(remaining.Count - 1);
        }

        var baseKey = EpgChannelMatcher.NormalizeName(string.Join(' ', remaining));
        return new NameAnalysis(baseKey, prefix, quality, timeShift, feed, regionTags, tags, RulesVersion);
    }
}
