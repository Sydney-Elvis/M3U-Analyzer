using System.Text.RegularExpressions;
using M3UAnalyzer.Domain.Catalog;

namespace M3UAnalyzer.Analysis.Matching;

/// <summary>What sort of thing an entry is, apart from being live, a movie or a series. The lowest value wins for a title that is listed as several.</summary>
public enum ContentKind
{
    /// <summary>A real channel, movie or series.</summary>
    Regular,

    /// <summary>A live entry that repeats one show or theme all day.</summary>
    Loop,

    /// <summary>A slot for one dated event.</summary>
    Event,

    /// <summary>A recording of something that was live.</summary>
    Replay,

    Adult,
}

/// <summary>Reads the kind from the group. A title alone never makes an entry adult, a replay or a loop.</summary>
public static partial class ContentKindReader
{
    public static ContentKind Read(ContentType type, string? group, bool isEvent)
    {
        var text = group ?? string.Empty;
        return AdultPattern().IsMatch(text) ? ContentKind.Adult
            : ReplayPattern().IsMatch(text) ? ContentKind.Replay
            : isEvent ? ContentKind.Event
            : type == ContentType.Live && LoopPattern().IsMatch(text) ? ContentKind.Loop
            : ContentKind.Regular;
    }

    // "Adult Swim", "Adult Animation" and "Young Adult" are ordinary television and film.
    [GeneratedRegex(@"(?<!\d)18\s?\+|\bXXX\b|🔞|(?<!\bYOUNG\s)\bADULTS?\b(?!\s+(?:SWIM|ANIMATION|CARTOONS?|EDUCATION))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AdultPattern();

    [GeneratedRegex(@"\bREPLAYS?\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ReplayPattern();

    [GeneratedRegex(@"(?<!\d)24\s?/\s?7(?!\d)", RegexOptions.CultureInvariant)]
    private static partial Regex LoopPattern();
}
