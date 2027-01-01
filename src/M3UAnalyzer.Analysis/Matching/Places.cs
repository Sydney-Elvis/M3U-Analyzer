namespace M3UAnalyzer.Analysis.Matching;

/// <summary>A country, or a region of several. Languages are two-letter codes; several mean that the place alone does not say which.</summary>
internal sealed record PlaceInfo(string Code, bool IsRegion, IReadOnlyList<string> Languages)
{
    public string? MainLanguage => Languages.Count == 1 ? Languages[0] : null;
}

/// <summary>The places and languages a group name can state.</summary>
internal static class Places
{
    public const string Arabic = "ARAB";
    public const string LatinAmerica = "LAT";

    /// <summary>Code, languages, then the ways it is written: upper case, without accents, a space for a hyphen.</summary>
    private static readonly (string Code, string Languages, string Names)[] Countries =
    [
        ("US", "en", "US,USA"), ("UK", "en", "UK,UNITED KINGDOM"), ("CA", "en,fr", "CA,CANADA"), ("AU", "en", "AUS,AUSTRALIA"),
        ("NZ", "en", "NEW ZEALAND"), ("IE", "en", "IRE,IRELAND"), ("FR", "fr", "FRANCE"), ("DE", "de", "GERMANY,DEUTSCHLAND"),
        ("IT", "it", "ITALY,ITALIA"), ("ES", "es", "SPAIN,ESPANA"), ("PT", "pt", "PORTUGAL"), ("BR", "pt", "BRAZIL,BRASIL"),
        ("MX", "es", "MEXICO"), ("AR", "es", "ARGENTINA"), ("CO", "es", "COLOMBIA"), ("PE", "es", "PERU"), ("CL", "es", "CHILE"),
        ("BO", "es", "BOLIVIA"), ("CR", "es", "COSTA RICA"), ("CU", "es", "CUBA"), ("EC", "es", "ECUADOR"), ("SV", "es", "EL SALVADOR"),
        ("GT", "es", "GUATEMALA"), ("HN", "es", "HONDURAS"), ("NI", "es", "NICARAGUA"), ("PA", "es", "PANAMA"), ("PY", "es", "PARAGUAY"),
        ("PR", "es", "PUERTO RICO"), ("DO", "es", "DOMINICAN REPUBLIC,REPUBLICA DOMINICANA"), ("UY", "es", "URUGUAY"), ("VE", "es", "VENEZUELA"),
        ("NL", "nl", "NETHERLANDS,NEDERLAND"), ("BE", "nl,fr,de", "BELGIUM,BELGIQUE,BELGIE"), ("CH", "de,fr,it", "SWITZERLAND,SCHWEIZ,SUISSE"),
        ("AT", "de", "AUSTRIA"), ("PL", "pl", "POLAND,POLSKA"), ("RO", "ro", "ROMANIA"), ("GR", "el", "GREECE"), ("CY", "el", "CYPRUS"),
        ("TR", "tr", "TURKEY,TURKIYE"), ("RU", "ru", "RUSSIA"), ("UA", "uk", "UKRAINE"), ("DK", "da", "DENMARK,DANMARK"),
        ("SE", "sv", "SWEDEN,SVERIGE"), ("NO", "no", "NORWAY,NORGE"), ("FI", "fi", "FINLAND,SUOMI"), ("AL", "sq", "ALBANIA"),
        ("BG", "bg", "BULGARIA"), ("CZ", "cs", "CZECHIA,CZECH REPUBLIC"), ("HU", "hu", "HUNGARY"), ("MT", "mt,en", "MALTA"),
        ("HR", "hr", "CROATIA"), ("RS", "sr", "SERBIA"), ("SI", "sl", "SLOVENIA"), ("BA", "bs,hr,sr", "BOSNIA,BOSNIA AND HERZEGOVINA"),
        ("MK", "mk", "MACEDONIA,NORTH MACEDONIA"), ("IL", "he", "ISRAEL"), ("IN", "hi,en,ta,te,bn,mr,pa,ml,kn,gu", "INDIA"),
        ("PK", "ur,en,pa", "PAKISTAN"), ("BD", "bn", "BANGLADESH"), ("AF", "fa,ps", "AFGHANISTAN"), ("IR", "fa", "IRAN"),
        ("AM", "hy", "ARMENIA"), ("AZ", "az", "AZERBAIJAN"), ("CN", "zh", "CHINA"), ("HK", "zh,en", "HONG KONG"), ("JP", "ja", "JAPAN"),
        ("KR", "ko", "KOREA,SOUTH KOREA"), ("VN", "vi", "VIETNAM"), ("TH", "th", "THAILAND"), ("SG", "en,zh,ms,ta", "SINGAPORE"),
        ("MY", "ms,en,zh,ta", "MALAYSIA"), ("ID", "id", "INDONESIA"), ("PH", "tl,en", "PHILIPPINES,PHILIPPINE"),
        ("ZA", "en,af,zu", "SOUTH AFRICA"), ("NG", "en", "NIGERIA"), ("SA", "ar", "SAUDI ARABIA"), ("AE", "ar", "UNITED ARAB EMIRATES"),
        ("EG", "ar", "EGYPT"), ("SY", "ar", "SYRIA"), ("LB", "ar", "LEBANON"), ("IQ", "ar", "IRAQ"), ("DZ", "ar", "ALGERIA"),
        ("MA", "ar", "MOROCCO"), ("QA", "ar", "QATAR"), ("KW", "ar", "KUWAIT"), ("BH", "ar", "BAHRAIN"), ("JO", "ar", "JORDAN"),
        ("OM", "ar", "OMAN"), ("PS", "ar", "PALESTINE"), ("TN", "ar", "TUNISIA"), ("LY", "ar", "LIBYA"), ("SD", "ar", "SUDAN"), ("YE", "ar", "YEMEN"),
    ];

    private static readonly (string Code, string Languages, string Names, string Members)[] Regions =
    [
        (Arabic, "ar", "ARABIC", "SA,AE,EG,SY,LB,IQ,DZ,MA,QA,KW,BH,JO,OM,PS,TN,LY,SD,YE"),
        (LatinAmerica, "es", "LAT,LATINO,LATIN AMERICA", "MX,AR,CO,PE,CL,BR,BO,CR,CU,EC,SV,GT,HN,NI,PA,PY,PR,DO,UY,VE"),
        ("CARIB", "en,es,fr,nl", "CARIBBEAN", "CU,DO,PR"),
        ("AFRICA", "en,fr,ar,pt,sw", "AFRICA", "ZA,NG,EG,DZ,MA,TN,LY,SD"),
        ("NORDIC", "sv,no,da,fi", "NORDIC", "SE,NO,DK,FI"),
        ("EXYU", "hr,sr,bs,mk,sl", "EX YU,EX YUGOSLAVIA", "HR,RS,SI,BA,MK"),
    ];

    private static readonly Dictionary<string, PlaceInfo> ByCode = Countries
        .Select(static item => new PlaceInfo(item.Code, false, item.Languages.Split(',')))
        .Concat(Regions.Select(static item => new PlaceInfo(item.Code, true, item.Languages.Split(','))))
        .ToDictionary(static place => place.Code, StringComparer.Ordinal);

    private static readonly Dictionary<string, PlaceInfo> ByName = Countries
        .Select(static item => (item.Code, item.Names))
        .Concat(Regions.Select(static item => (item.Code, item.Names)))
        .SelectMany(static item => item.Names.Split(',').Select(name => (Name: name, Place: ByCode[item.Code])))
        .ToDictionary(static item => item.Name, static item => item.Place, StringComparer.Ordinal);

    private static readonly Dictionary<string, string[]> MembersOf = Regions.ToDictionary(static item => item.Code, static item => item.Members.Split(','), StringComparer.Ordinal);

    public static PlaceInfo? Find(string? code) => code is null ? null : ByCode.GetValueOrDefault(code);

    public static PlaceInfo? Named(string name) => ByName.GetValueOrDefault(name);

    public static IReadOnlyCollection<PlaceInfo> All => ByCode.Values;

    /// <summary>The countries of a region. Empty for a country.</summary>
    public static IReadOnlyList<string> Members(string code) => MembersOf.GetValueOrDefault(code) ?? [];
}
