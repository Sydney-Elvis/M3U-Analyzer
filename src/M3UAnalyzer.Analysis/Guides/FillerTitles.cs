using M3UAnalyzer.Domain.Epg;

namespace M3UAnalyzer.Analysis.Guides;

/// <summary>
/// Titles that say nothing about what is on. "No Game Today" and "To Be Announced" were found in real guides; the others
/// are common wordings. "Paid Programming" is not here on purpose: it is what the channel really shows.
/// The list may change without importing again, because only fingerprints are compared.
/// </summary>
public static class FillerTitles
{
    private static readonly HashSet<uint> Fingerprints =
    [
        TitleFingerprint.Nothing,
        .. new[]
        {
            "No Game Today", "No Games Today", "No Game Scheduled", "No Event Today", "No Events Today", "No Event Scheduled", "No Event",
            "To Be Announced", "TBA", "To Be Determined", "TBD",
            "No Information", "No Information Available", "Information Not Available", "Not Available",
            "No Programme", "No Program", "No Programme Information", "No Program Information",
            "No Programme Information Available", "No Program Information Available",
            "No Programme Available", "No Program Available", "No Programming", "No Scheduled Programming",
            "No Data", "No Data Available", "No Guide Data", "No EPG", "No EPG Available", "No Listings", "No Listings Available", "No Schedule",
            "Off Air", "Off the Air", "Sign Off",
        }.Select(TitleFingerprint.Of),
    ];

    /// <summary>True for a filler phrase, and for a title that is only the name of the channel.</summary>
    public static bool IsFiller(uint title, uint channelName) => title == channelName || Fingerprints.Contains(title);
}
