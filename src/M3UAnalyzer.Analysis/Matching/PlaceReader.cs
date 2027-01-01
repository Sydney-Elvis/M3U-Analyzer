using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace M3UAnalyzer.Analysis.Matching;

/// <summary>Where an entry is from and what language it is in, as far as the provider says.</summary>
/// <param name="Country">Part of a channel's identity. Never a region, except "LAT".</param>
/// <param name="Place">The country, or the region when no country is known.</param>
/// <param name="Language">Null when it is not stated and the place does not settle it.</param>
/// <param name="PossibleLanguages">What the language can be when it is not known. Empty when nothing can be said.</param>
public sealed record PlaceReading(string? Country, string? Place, string? Language, IReadOnlyList<string> PossibleLanguages)
{
    public static PlaceReading Unknown { get; } = new(null, null, null, []);
}

/// <summary>Reads country, region and language from a group and a name.</summary>
public static partial class PlaceReader
{
    private const int LongestName = 3;

    private sealed record GroupReading(PlaceInfo? Place, string? Language, bool Mixed)
    {
        public static GroupReading Empty { get; } = new(null, null, false);
    }

    /// <summary>For movies and series, where only the group says something.</summary>
    public static PlaceReading FromGroup(string? group)
    {
        var read = ReadGroup(group);
        return Result(read.Place, read.Language, read.Mixed);
    }

    /// <param name="nameCountry">The country the name itself states, as a code of <see cref="Countries"/>.</param>
    /// <param name="isUsStation">True when the name has the layout "ST | CITY | NETWORK".</param>
    internal static PlaceReading Read(string? name, string? group, string? nameCountry, bool isUsStation)
    {
        var read = ReadGroup(group);
        // In an Arabic group "AR" means Arabic, not Argentina.
        var stated = read.Place?.Code == Places.Arabic && nameCountry == "AR" ? read.Place : Places.Find(nameCountry);
        var place = isUsStation ? Places.Find("US")
            : read.Place is { IsRegion: false } country ? country
            : stated is { IsRegion: false } own ? own
            : read.Place ?? stated;

        var language = Tag(name, place) ?? read.Language ?? (stated?.Code == Places.LatinAmerica ? stated.MainLanguage : null);
        return Result(place, language, read.Mixed);
    }

    private static PlaceReading Result(PlaceInfo? place, string? language, bool mixed)
    {
        if (place is null && language is null)
        {
            return PlaceReading.Unknown;
        }

        language ??= mixed ? null : place?.MainLanguage;
        return new PlaceReading(
            place is null || (place.IsRegion && place.Code != Places.LatinAmerica) ? null : place.Code,
            place?.Code,
            language,
            language is not null || mixed || place is null ? [] : place.Languages);
    }

    /// <summary>A language written as a second code: "CA | (IT) News", "CA (FR) News", "CA-FR | News".</summary>
    private static string? Tag(string? name, PlaceInfo? place)
    {
        if (name is null || TagPattern().Match(name) is not { Success: true } match || Countries.Code(match.Groups["c"].Value) is not { } first)
        {
            return null;
        }

        // In the US the second code can be a state: "CO-AL | City".
        if (place?.Code == "US" && match.Groups["state"].Success)
        {
            return null;
        }

        var second = Countries.Code(match.Groups["l"].Success ? match.Groups["l"].Value : match.Groups["state"].Value);
        return second is null || second == first ? null : Places.Find(second)?.MainLanguage;
    }

    private static GroupReading ReadGroup(string? group)
    {
        if (string.IsNullOrWhiteSpace(group))
        {
            return GroupReading.Empty;
        }

        var text = Plain(group);
        var start = 0;
        while (start < text.Length && !char.IsLetterOrDigit(text[start]))
        {
            start++;
        }

        if (PlaceAt(text, start, out var end) is not { } place)
        {
            return EnglishPattern().IsMatch(text[start..]) ? new GroupReading(null, "en", false) : GroupReading.Empty;
        }

        var next = SkipSpaces(text, end);
        if (next < text.Length && text[next] == '/' && PlaceAt(text, SkipSpaces(text, next + 1), out _) is not null)
        {
            // "INDIA/PAKISTAN" is for both, so it says neither.
            return GroupReading.Empty;
        }

        // "AR | Egypt", "EX-YU | Croatia": the country is more exact than the region.
        if (place.IsRegion && next < text.Length && text[next] == '|' && PlaceAt(text, SkipSpaces(text, next + 1), out var innerEnd) is { IsRegion: false } inner)
        {
            (place, end) = (inner, innerEnd);
        }

        var rest = text[end..];
        return new GroupReading(
            place,
            FrenchPattern().IsMatch(rest) ? "fr" : LatinPattern().IsMatch(rest) ? "es" : null,
            MixedPattern().IsMatch(rest));
    }

    /// <summary>The longest place name that starts here and ends with a word.</summary>
    private static PlaceInfo? PlaceAt(string text, int start, out int end)
    {
        PlaceInfo? found = null;
        var words = new StringBuilder();
        end = start;
        var position = start;
        for (var count = 0; count < LongestName && position < text.Length && char.IsLetter(text[position]); count++)
        {
            var word = position;
            while (position < text.Length && char.IsLetterOrDigit(text[position]))
            {
                position++;
            }

            words.Append(count == 0 ? string.Empty : " ").Append(text, word, position - word);
            if ((Places.Named(words.ToString()) ?? (count == 0 ? ByCode(text, word, position) : null)) is { } place)
            {
                (found, end) = (place, position);
            }

            while (position < text.Length && text[position] is ' ' or '-')
            {
                position++;
            }
        }

        return found;
    }

    /// <summary>A code such as "NO" or "IN" is a word too, so it only counts with a bar or colon behind it.</summary>
    private static PlaceInfo? ByCode(string text, int start, int end)
    {
        var next = SkipSpaces(text, end);
        if (end - start != 2 || next >= text.Length || text[next] is not ('|' or ':'))
        {
            return null;
        }

        var code = text[start..end];
        return Places.Find(code == "AR" ? Places.Arabic : Countries.Code(code));
    }

    private static int SkipSpaces(string text, int position)
    {
        while (position < text.Length && char.IsWhiteSpace(text[position]))
        {
            position++;
        }

        return position;
    }

    /// <summary>Upper case without accents.</summary>
    private static string Plain(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var character in text.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(char.ToUpperInvariant(character));
            }
        }

        return builder.ToString();
    }

    [GeneratedRegex(@"^\s*\|?\s*(?<c>[A-Z]{2,3})(?:\s*(?:[|:]\s*)?\(\s*(?<l>[A-Z]{2})\s*\|?\s*\)|-(?<state>[A-Z]{2})\s*[|:])")]
    private static partial Regex TagPattern();

    [GeneratedRegex(@"^EN\s*[^\p{L}\p{Nd}\s]")]
    private static partial Regex EnglishPattern();

    [GeneratedRegex(@"\b(?:FRANCAIS|FRENCH)\b")]
    private static partial Regex FrenchPattern();

    [GeneratedRegex(@"\b(?:LATINO|LATIN|UNIVISION|TELEMUNDO|UNIMAS|GALAVISION)\b")]
    private static partial Regex LatinPattern();

    [GeneratedRegex(@"\b(?:INTERNATIONALS?|ASIAN)\b")]
    private static partial Regex MixedPattern();
}
