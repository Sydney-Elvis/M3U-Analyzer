namespace M3UAnalyzer.Analysis.Matching;

/// <summary>The ways providers name a country or market in a channel name or group.</summary>
internal static class Countries
{
    private static readonly Dictionary<string, string> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        ["US"] = "US", ["USA"] = "US", ["UK"] = "UK", ["GB"] = "UK", ["CA"] = "CA", ["CANADA"] = "CA",
        ["AU"] = "AU", ["AUSTRALIA"] = "AU", ["NZ"] = "NZ", ["IE"] = "IE", ["IRELAND"] = "IE",
        ["FR"] = "FR", ["FRANCE"] = "FR", ["DE"] = "DE", ["GERMANY"] = "DE", ["IT"] = "IT", ["ITALY"] = "IT",
        ["ES"] = "ES", ["SPAIN"] = "ES", ["ESPAÑA"] = "ES", ["PT"] = "PT", ["PORTUGAL"] = "PT",
        ["BR"] = "BR", ["BRAZIL"] = "BR", ["BRASIL"] = "BR", ["MX"] = "MX", ["MEXICO"] = "MX",
        ["LAT"] = "LAT", ["LATINO"] = "LAT", ["AR"] = "AR", ["ARGENTINA"] = "AR", ["CO"] = "CO", ["COLOMBIA"] = "CO",
        ["PE"] = "PE", ["PERU"] = "PE", ["CL"] = "CL", ["CHILE"] = "CL", ["NL"] = "NL", ["NETHERLANDS"] = "NL",
        ["BE"] = "BE", ["BELGIUM"] = "BE", ["CH"] = "CH", ["SWITZERLAND"] = "CH", ["AT"] = "AT", ["AUSTRIA"] = "AT",
        ["PL"] = "PL", ["POLAND"] = "PL", ["RO"] = "RO", ["ROMANIA"] = "RO", ["GR"] = "GR", ["GREECE"] = "GR",
        ["TR"] = "TR", ["TURKEY"] = "TR", ["RU"] = "RU", ["RUSSIA"] = "RU", ["IN"] = "IN", ["INDIA"] = "IN",
        ["PK"] = "PK", ["PAKISTAN"] = "PK", ["PH"] = "PH", ["PHILIPPINES"] = "PH", ["DK"] = "DK", ["DENMARK"] = "DK",
        ["SE"] = "SE", ["SWEDEN"] = "SE", ["NO"] = "NO", ["NORWAY"] = "NO", ["FI"] = "FI", ["FINLAND"] = "FI",
        ["AL"] = "AL", ["ALBANIA"] = "AL", ["BG"] = "BG", ["BULGARIA"] = "BG", ["CZ"] = "CZ", ["HU"] = "HU",
        ["IL"] = "IL", ["AE"] = "AE", ["SA"] = "SA", ["ZA"] = "ZA", ["ID"] = "ID", ["INDONESIA"] = "ID",
    };

    public static string? Code(string word) => Names.GetValueOrDefault(word.Trim());

    /// <summary>
    /// How a group's country was read before <see cref="PlaceReader"/>. Do not improve it: name keys and the former
    /// keys of channels depend on it, and a person's saved answers are found by those.
    /// </summary>
    public static string? FormerFromGroup(string? group)
    {
        if (string.IsNullOrWhiteSpace(group))
        {
            return null;
        }

        var first = group.Split([' ', '|', ':', '-', '/'], 2, StringSplitOptions.RemoveEmptyEntries);
        // Short codes such as "ID" or "NO" are words too; in a group only a longer name or US/UK counts.
        return first.Length > 0 && (first[0].Length > 2 || first[0] is "US" or "UK" or "CA") ? Code(first[0]) : null;
    }
}
