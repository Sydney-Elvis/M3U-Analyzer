using M3UAnalyzer.Analysis.Matching;
using M3UAnalyzer.Domain.Catalog;

namespace M3UAnalyzer.Application.Comparing;

/// <summary>How matches are worded, on screen and in the export.</summary>
public static class ComparisonText
{
    public static string Kind(WorkKind kind) => kind switch
    {
        WorkKind.LocalChannel => "Local channel",
        _ => kind.ToString(),
    };

    public static string Level(MatchLevel level, string nameA, string nameB) => level switch
    {
        MatchLevel.Same => "Same",
        MatchLevel.SameOtherQuality => "Same, other quality",
        MatchLevel.Unsure => "Unsure",
        MatchLevel.OnlyA => $"Only in {nameA}",
        _ => $"Only in {nameB}",
    };

    public static string Quality(Work? work) => work is null ? string.Empty : work.Quality == VideoQuality.Unknown ? "not stated" : work.Quality.ToString();
}
