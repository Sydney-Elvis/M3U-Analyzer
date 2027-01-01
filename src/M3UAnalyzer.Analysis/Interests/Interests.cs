using M3UAnalyzer.Analysis.Matching;

namespace M3UAnalyzer.Analysis.Interests;

public enum PickKind { Language, Country, Region }

/// <summary>One thing a person is interested in, such as the language "it" or the country "US".</summary>
public sealed record Pick(PickKind Kind, string Code)
{
    private static readonly Dictionary<string, Pick> Known = Places.All
        .Select(static place => new Pick(place.IsRegion ? PickKind.Region : PickKind.Country, place.Code))
        .Concat(Places.All.SelectMany(static place => place.Languages).Distinct(StringComparer.Ordinal).Select(static code => new Pick(PickKind.Language, code)))
        .ToDictionary(static pick => pick.ToString(), StringComparer.Ordinal);

    /// <summary>Everything that can be picked.</summary>
    public static IReadOnlyCollection<Pick> All => Known.Values;

    public string Name => Kind switch
    {
        PickKind.Language => PlaceNames.Language(Code),
        PickKind.Country => PlaceNames.Country(Code),
        _ => PlaceNames.Place(Code),
    } ?? Code;

    /// <summary>Null when this version does not know it.</summary>
    public static Pick? Parse(string text) => Known.GetValueOrDefault(text);

    public override string ToString() => $"{Kind.ToString().ToLowerInvariant()}:{Code}";
}

public enum Interest
{
    Mine,
    Other,

    /// <summary>The provider does not say enough, and it could be one of the picks.</summary>
    Unknown,
}

/// <summary>What a person is interested in. Several picks mean any of them.</summary>
public sealed class PickSet(IEnumerable<Pick> picks)
{
    public static PickSet Empty { get; } = new([]);

    public IReadOnlyList<Pick> Picks { get; } = picks.Distinct().ToList();

    public bool IsEmpty => Picks.Count == 0;

    public Interest Judge(PlaceReading where)
    {
        ArgumentNullException.ThrowIfNull(where);
        return Picks.Any(pick => Fits(pick, where)) ? Interest.Mine
            : Picks.Any(pick => CouldFit(pick, where)) ? Interest.Unknown
            : Interest.Other;
    }

    private static bool Fits(Pick pick, PlaceReading where) => pick.Kind switch
    {
        PickKind.Language => where.Language == pick.Code,
        _ => where.Place is { } place && (place == pick.Code || Places.Members(pick.Code).Contains(place)),
    };

    /// <summary>Only asked when the pick does not fit.</summary>
    private static bool CouldFit(Pick pick, PlaceReading where)
    {
        if (pick.Kind == PickKind.Language)
        {
            return where.Language is null && (where.PossibleLanguages.Count == 0 || where.PossibleLanguages.Contains(pick.Code));
        }

        if (where.Place is { } place)
        {
            // "Nordic" can be Sweden.
            return Places.Members(place).Contains(pick.Code);
        }

        // Something in English without a place is hardly from Italy.
        return where.Language is null || Places.Find(pick.Code) is not { } picked || picked.Languages.Contains(where.Language);
    }
}
