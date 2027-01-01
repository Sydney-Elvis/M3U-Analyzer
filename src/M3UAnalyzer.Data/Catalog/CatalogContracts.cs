using M3UAnalyzer.Domain.Catalog;

namespace M3UAnalyzer.Data.Catalog;

public enum CatalogSort { Ordinal, Title }

/// <param name="GroupIds">Empty means every group.</param>
/// <param name="ExcludeGroups">True hides the chosen groups instead of showing only them.</param>
public sealed record CatalogQuery(
    string SnapshotId,
    ContentType? ContentType = null,
    IReadOnlyList<long>? GroupIds = null,
    bool ExcludeGroups = false,
    string? Text = null,
    VideoQuality? Quality = null,
    CatalogSort Sort = CatalogSort.Ordinal,
    int Page = 1,
    int PageSize = 200);

public sealed record CatalogListItem(long ItemId, int Ordinal, ContentType ContentType, string DisplayTitle, string GroupNames, string? TvgId, VideoQuality Quality, bool Shaded = false);

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int TotalCount, int Page, int PageSize);

public sealed record GroupListItem(long GroupId, ContentType ContentType, string RawName, int ItemCount);

/// <summary>Everything stored about one item. Has no stream address: none is stored.</summary>
public sealed record ItemDetail(
    long ItemId,
    ContentType ContentType,
    ContentTypeBasis ContentTypeBasis,
    string RawTitle,
    string DisplayTitle,
    bool DisplayTitleIsFallback,
    string? ProviderItemId,
    string? TvgId,
    string? TvgName,
    int? Year,
    string? ContainerExtension,
    IReadOnlyList<string> GroupNames,
    IReadOnlyDictionary<string, string> Attributes,
    string? BaseKey,
    string? Prefix,
    VideoQuality Quality,
    int? TimeShiftHours,
    string? Feed,
    string? RegionTags);

public sealed record GroupLink(long GroupId, long ItemId);

/// <summary>One entry as it is exported. Has no stream address and no stream key.</summary>
public sealed record ExportItem(
    long ItemId,
    int Ordinal,
    ContentType ContentType,
    ContentTypeBasis Basis,
    string RawTitle,
    string DisplayTitle,
    string? TvgId,
    string? TvgName,
    int? Year,
    string? ContainerExtension,
    IReadOnlyDictionary<string, string> Attributes,
    string? BaseKey,
    string? Prefix,
    VideoQuality Quality,
    int? TimeShiftHours,
    string? Feed,
    string? RegionTags);
