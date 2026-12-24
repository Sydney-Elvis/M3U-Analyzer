namespace M3UAnalyzer.Domain.Catalog;

public enum VideoQuality
{
    Unknown,
    SD,
    HD,
    FHD,
    UHD,
}

/// <summary>Derived, rule-based reading of a display name. Never replaces the raw title.</summary>
public sealed record NameAnalysis(
    string BaseKey,
    string? Prefix,
    VideoQuality Quality,
    int? TimeShiftHours,
    string? Feed,
    IReadOnlyList<string> RegionTags,
    IReadOnlyList<string> Tags,
    int RulesVersion);
