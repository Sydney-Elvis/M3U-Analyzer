namespace M3UAnalyzer.Analysis.Matching;

/// <summary>How places and languages are written on screen and in exports.</summary>
public static class PlaceNames
{
    private static readonly Dictionary<string, string> Regions = new(StringComparer.Ordinal)
    {
        [Places.Arabic] = "Arabic", [Places.LatinAmerica] = "Latin America", ["CARIB"] = "Caribbean", ["AFRICA"] = "Africa", ["NORDIC"] = "Nordic", ["EXYU"] = "Ex-Yugoslavia",
    };

    private static readonly Dictionary<string, string> Languages = new(StringComparer.Ordinal)
    {
        ["af"] = "Afrikaans", ["ar"] = "Arabic", ["az"] = "Azerbaijani", ["bg"] = "Bulgarian", ["bn"] = "Bengali", ["bs"] = "Bosnian", ["cs"] = "Czech",
        ["da"] = "Danish", ["de"] = "German", ["el"] = "Greek", ["en"] = "English", ["es"] = "Spanish", ["fa"] = "Persian", ["fi"] = "Finnish", ["fr"] = "French",
        ["gu"] = "Gujarati", ["he"] = "Hebrew", ["hi"] = "Hindi", ["hr"] = "Croatian", ["hu"] = "Hungarian", ["hy"] = "Armenian", ["id"] = "Indonesian",
        ["it"] = "Italian", ["ja"] = "Japanese", ["kn"] = "Kannada", ["ko"] = "Korean", ["mk"] = "Macedonian", ["ml"] = "Malayalam", ["mr"] = "Marathi",
        ["ms"] = "Malay", ["mt"] = "Maltese", ["nl"] = "Dutch", ["no"] = "Norwegian", ["pa"] = "Punjabi", ["pl"] = "Polish", ["ps"] = "Pashto", ["pt"] = "Portuguese",
        ["ro"] = "Romanian", ["ru"] = "Russian", ["sl"] = "Slovenian", ["sq"] = "Albanian", ["sr"] = "Serbian", ["sv"] = "Swedish", ["sw"] = "Swahili",
        ["ta"] = "Tamil", ["te"] = "Telugu", ["th"] = "Thai", ["tl"] = "Filipino", ["tr"] = "Turkish", ["uk"] = "Ukrainian", ["ur"] = "Urdu", ["vi"] = "Vietnamese",
        ["zh"] = "Chinese", ["zu"] = "Zulu",
    };

    /// <summary>A country stays its code, as everywhere in the app. A region gets its name.</summary>
    public static string? Place(string? code) => code is null ? null : Regions.GetValueOrDefault(code, code);

    public static string? Language(string? code) => code is null ? null : Languages.GetValueOrDefault(code, code);
}
