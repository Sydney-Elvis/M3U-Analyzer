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

    private static readonly Dictionary<string, string> Countries = new(StringComparer.Ordinal)
    {
        ["US"] = "United States", ["UK"] = "United Kingdom", ["CA"] = "Canada", ["AU"] = "Australia", ["NZ"] = "New Zealand", ["IE"] = "Ireland",
        ["FR"] = "France", ["DE"] = "Germany", ["IT"] = "Italy", ["ES"] = "Spain", ["PT"] = "Portugal", ["BR"] = "Brazil", ["MX"] = "Mexico",
        ["AR"] = "Argentina", ["CO"] = "Colombia", ["PE"] = "Peru", ["CL"] = "Chile", ["BO"] = "Bolivia", ["CR"] = "Costa Rica", ["CU"] = "Cuba",
        ["EC"] = "Ecuador", ["SV"] = "El Salvador", ["GT"] = "Guatemala", ["HN"] = "Honduras", ["NI"] = "Nicaragua", ["PA"] = "Panama",
        ["PY"] = "Paraguay", ["PR"] = "Puerto Rico", ["DO"] = "Dominican Republic", ["UY"] = "Uruguay", ["VE"] = "Venezuela", ["NL"] = "Netherlands",
        ["BE"] = "Belgium", ["CH"] = "Switzerland", ["AT"] = "Austria", ["PL"] = "Poland", ["RO"] = "Romania", ["GR"] = "Greece", ["CY"] = "Cyprus",
        ["TR"] = "Turkey", ["RU"] = "Russia", ["UA"] = "Ukraine", ["DK"] = "Denmark", ["SE"] = "Sweden", ["NO"] = "Norway", ["FI"] = "Finland",
        ["AL"] = "Albania", ["BG"] = "Bulgaria", ["CZ"] = "Czechia", ["HU"] = "Hungary", ["MT"] = "Malta", ["HR"] = "Croatia", ["RS"] = "Serbia",
        ["SI"] = "Slovenia", ["BA"] = "Bosnia and Herzegovina", ["MK"] = "North Macedonia", ["IL"] = "Israel", ["IN"] = "India", ["PK"] = "Pakistan",
        ["BD"] = "Bangladesh", ["AF"] = "Afghanistan", ["IR"] = "Iran", ["AM"] = "Armenia", ["AZ"] = "Azerbaijan", ["CN"] = "China",
        ["HK"] = "Hong Kong", ["JP"] = "Japan", ["KR"] = "South Korea", ["VN"] = "Vietnam", ["TH"] = "Thailand", ["SG"] = "Singapore",
        ["MY"] = "Malaysia", ["ID"] = "Indonesia", ["PH"] = "Philippines", ["ZA"] = "South Africa", ["NG"] = "Nigeria", ["SA"] = "Saudi Arabia",
        ["AE"] = "United Arab Emirates", ["EG"] = "Egypt", ["SY"] = "Syria", ["LB"] = "Lebanon", ["IQ"] = "Iraq", ["DZ"] = "Algeria",
        ["MA"] = "Morocco", ["QA"] = "Qatar", ["KW"] = "Kuwait", ["BH"] = "Bahrain", ["JO"] = "Jordan", ["OM"] = "Oman", ["PS"] = "Palestine",
        ["TN"] = "Tunisia", ["LY"] = "Libya", ["SD"] = "Sudan", ["YE"] = "Yemen",
    };

    /// <summary>The full name of a country, for choosing one. Null for anything else.</summary>
    public static string? Country(string code) => Countries.GetValueOrDefault(code);

    /// <summary>A country stays its code, as everywhere in the app. A region gets its name.</summary>
    public static string? Place(string? code) => code is null ? null : Regions.GetValueOrDefault(code, code);

    public static string? Language(string? code) => code is null ? null : Languages.GetValueOrDefault(code, code);
}
