using System.Globalization;
using System.Text.RegularExpressions;
using M3UAnalyzer.Domain.Catalog;

namespace M3UAnalyzer.Analysis.Matching;

public enum ChannelSkip
{
    None,

    /// <summary>A decoration row that only heads a list.</summary>
    Heading,

    /// <summary>A slot for one dated event; it has no identity to compare.</summary>
    Event,
}

/// <param name="Country">Null when neither the name nor the group says.</param>
/// <param name="CallSign">Set only for a local station, with its subchannel ("KZZA", "KZZA2").</param>
public sealed record ChannelName(
    string Key,
    string? Country,
    string? Feed,
    int? TimeShiftHours,
    string? CallSign,
    string? Network,
    VideoQuality Quality,
    ChannelSkip Skip)
{
    public PlaceReading Where { get; init; } = PlaceReading.Unknown;

    /// <summary>The country as it was read before <see cref="PlaceReader"/>.</summary>
    internal string? FormerCountry { get; init; }
}

/// <summary>Reads what a live channel name says. Numbers stay part of the name: "News 4" is not "News 5".</summary>
public static partial class ChannelNameReader
{
    public static ChannelName Read(string? name, string? group)
    {
        var text = (name ?? string.Empty).Trim();
        var whole = text;
        if (HeadingPattern().IsMatch(text))
        {
            return Skipped(ChannelSkip.Heading);
        }

        if (EventPattern().IsMatch(text))
        {
            return Skipped(ChannelSkip.Event);
        }

        text = text.Replace("\u1D41\u1D34\u1D30", " UHD ", StringComparison.Ordinal).Replace("\u1D34\u1D30", " HD ", StringComparison.Ordinal);
        text = DecorationPattern().Replace(text, " ").Replace('◈', '|').Replace('‧', ' ').Trim();

        string? country = null;
        var isUsStation = false;
        var network = NetworkPattern().Match(text) is { Success: true } found ? found.Value.ToUpperInvariant() : null;

        // "ST | CITY | NET - CALL": the first part is a US state, so "CA" here is not Canada.
        if (network is not null && StateCityPattern().Match(text) is { Success: true } local)
        {
            country = "US";
            isUsStation = true;
            text = local.Groups["rest"].Value;
        }
        else if (PrefixPattern().Match(text) is { Success: true } prefix && Countries.Code(prefix.Groups["c"].Value) is { } code)
        {
            country = code;
            text = text[prefix.Length..];
        }
        else if (SpacePrefixPattern().Match(text) is { Success: true } spaced)
        {
            country = Countries.Code(spaced.Groups["c"].Value);
            text = text[spaced.Length..];
        }

        var stated = country;
        country ??= Countries.FormerFromGroup(group);

        string? callSign = null;
        if (network is not null && CallSignPattern().Match(text) is { Success: true } call)
        {
            var subchannel = call.Groups["n"].Value;
            callSign = call.Groups["c"].Value + (subchannel is "" or "1" ? string.Empty : subchannel);
        }

        var quality = VideoQuality.Unknown;
        foreach (Match match in QualityPattern().Matches(text))
        {
            var found2 = match.Value.ToUpperInvariant() switch
            {
                "UHD" or "4K" or "2160P" => VideoQuality.UHD,
                "FHD" or "1080P" or "1080I" => VideoQuality.FHD,
                "HD" or "720P" => VideoQuality.HD,
                _ => VideoQuality.SD,
            };
            quality = found2 > quality ? found2 : quality;
        }

        text = QualityPattern().Replace(text, " ");
        text = TechnicalPattern().Replace(text, " ");

        string? feed = null;
        text = FeedPattern().Replace(text, match =>
        {
            feed = match.Groups["f"].Value.ToUpperInvariant();
            return " ";
        });

        int? shift = null;
        text = ShiftPattern().Replace(text, match =>
        {
            shift = int.Parse(match.Groups["h"].Value, CultureInfo.InvariantCulture);
            return " ";
        });

        // A country in brackets, "(MX)", names the market when nothing else did.
        text = BracketCountryPattern().Replace(text, match =>
        {
            if (Countries.Code(match.Groups["c"].Value) is not { } bracketed)
            {
                return match.Value;
            }

            stated ??= country is null ? bracketed : null;
            country ??= bracketed;
            return country == bracketed ? " " : match.Value;
        });

        // What was cut from the name above still follows the former country, so that no name key changes.
        var where = PlaceReader.Read(whole, group, stated, isUsStation);
        return new ChannelName(NameText.Key(text), where.Country, feed, shift, callSign, network, quality, ChannelSkip.None)
        {
            Where = where,
            FormerCountry = country,
        };
    }

    private static ChannelName Skipped(ChannelSkip reason) => new(string.Empty, null, null, null, null, null, VideoQuality.Unknown, reason);

    [GeneratedRegex(@"^[^\p{L}\p{Nd}]*(?:[▂▄▅▆█●★▼✪♦■#=*]\s*){2,}|^\s*(?:-{3,}|▼)")]
    private static partial Regex HeadingPattern();

    [GeneratedRegex(@"[0-9]{4}-[0-9]{2}-[0-9]{2}[ T][0-9]{2}:[0-9]{2}|\b[0-9]{1,2}:[0-9]{2}\s*(?:AM|PM)\b|\([0-9]{1,2}:[0-9]{2}\)|\bNO EVENT\b|\bNO PROGRAMME\b|\bEvent\s*[0-9]+\s*$|[0-9]\s*[:|]\s*$|\bvs\b.*\b[0-9]{1,2}(?::[0-9]{2}|\s?[AP]M)\b|\b[0-9]{1,2}(?::[0-9]{2}|\s?[AP]M)\b.*\bvs\b", RegexOptions.IgnoreCase)]
    private static partial Regex EventPattern();

    [GeneratedRegex(@"[℠™®•●★✪♥▼\u1D2C-\u1D6A\u2070-\u209F]+")]
    private static partial Regex DecorationPattern();

    [GeneratedRegex(@"\b(?:ABC|NBC|CBS|FOX|PBS|CW|TELEMUNDO|UNIVISION)\b", RegexOptions.IgnoreCase)]
    private static partial Regex NetworkPattern();

    [GeneratedRegex(@"^[A-Z]{2}(?:-[A-Z]{2})?\s*\|\s*[^|]{2,}\|\s*(?<rest>.+)$")]
    private static partial Regex StateCityPattern();

    [GeneratedRegex(@"^\|?\s*(?<c>[\p{L}]{2,11})\s*(?:\||:|\]|\s-\s)\s*")]
    private static partial Regex PrefixPattern();

    [GeneratedRegex(@"^(?<c>US|UK|CA)\s+(?=\S)")]
    private static partial Regex SpacePrefixPattern();

    // EAST and WEST look like call signs.
    [GeneratedRegex(@"(?:\(|-\s+)(?<c>(?!(?:WEST|KIDS)\b)[KW][A-Z]{2,3})(?:-(?:DT|TV|CD|LD)?(?<n>[0-9])?)?(?=\)|\s|$)")]
    private static partial Regex CallSignPattern();

    [GeneratedRegex(@"(?<![\p{L}\p{Nd}])(?:UHD|4K|2160P|FHD|1080[PI]|HD|720P|SD)(?![\p{L}\p{Nd}+])", RegexOptions.IgnoreCase)]
    private static partial Regex QualityPattern();

    [GeneratedRegex(@"(?<![\p{L}\p{Nd}])(?:HEVC|H\.?26[45]|HDR|RAW|VIP|BACKUP|HQ|LQ|[0-9]{2}FPS)(?![\p{L}\p{Nd}])", RegexOptions.IgnoreCase)]
    private static partial Regex TechnicalPattern();

    [GeneratedRegex(@"[\(\[]\s*(?<f>East|West|Pacific)\s*[\)\]]|\s(?<f>East|West|Pacific)\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex FeedPattern();

    [GeneratedRegex(@"(?<=\s)\+\s?(?<h>[0-9]{1,2})(?![\p{L}\p{Nd}])")]
    private static partial Regex ShiftPattern();

    [GeneratedRegex(@"[\(\[]\s*(?<c>[A-Za-z]{2,3})\s*[\)\]]")]
    private static partial Regex BracketCountryPattern();
}
