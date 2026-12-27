using M3UAnalyzer.Domain.Catalog;
using M3UAnalyzer.Domain.Imports;
using M3UAnalyzer.Domain.Reports;
using Microsoft.EntityFrameworkCore;

namespace M3UAnalyzer.Data.Catalog;

/// <summary>One item as the duplicate and quality rules see it. StreamKey is a hash, never an address.</summary>
public sealed record ReportItem(
    long ItemId,
    ContentType ContentType,
    string DisplayTitle,
    string? FirstGroupName,
    string? StreamKey,
    NameAnalysis Name);

public sealed record ReportGroup(long GroupId, ContentType ContentType, string RawName, int ItemCount);

/// <summary>How the newest import of a source ended. <see cref="Error"/> was redacted before it was stored.</summary>
public sealed record LatestImport(string SourceId, SnapshotStatus Status, DateTime StartedUtc, string? Error, int ItemsInCurrent);

public sealed class SnapshotReportQueries(IDbContextFactory<AnalyzerDbContext> contextFactory)
{
    public async Task<IReadOnlyDictionary<string, LatestImport>> GetLatestImportsAsync(CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var result = new Dictionary<string, LatestImport>(StringComparer.Ordinal);
        foreach (var source in await db.Sources.AsNoTracking().ToListAsync(cancellationToken))
        {
            var latest = await db.Snapshots.AsNoTracking().Where(item => item.SourceId == source.Id)
                .OrderByDescending(static item => item.StartedUtc).FirstOrDefaultAsync(cancellationToken);
            if (latest is not null)
            {
                var items = await db.Items.CountAsync(item => item.SnapshotId == source.CurrentSnapshotId, cancellationToken);
                result[source.Id] = new LatestImport(source.Id, latest.Status, latest.StartedUtc, latest.ErrorSummary, items);
            }
        }

        return result;
    }

    public async Task<SnapshotAggregates?> GetAggregatesAsync(string snapshotId, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var snapshot = await db.Snapshots.AsNoTracking().SingleOrDefaultAsync(item => item.Id == snapshotId, cancellationToken);
        if (snapshot is null)
        {
            return null;
        }

        var sourceName = await db.Sources.Where(item => item.Id == snapshot.SourceId).Select(item => item.Name).SingleAsync(cancellationToken);
        var sections = await db.SnapshotSections.AsNoTracking().Where(item => item.SnapshotId == snapshotId)
            .Select(item => new SectionFact(item.Section, item.Status, item.ItemCount, item.ErrorSummary))
            .ToListAsync(cancellationToken);
        var groups = await db.CatalogGroups.AsNoTracking().Where(item => item.SnapshotId == snapshotId).ToListAsync(cancellationToken);
        var groupStats = groups.GroupBy(static group => group.ContentType).OrderBy(static set => set.Key).Select(static set =>
        {
            var largest = set.OrderByDescending(static group => group.ItemCount).ThenBy(static group => group.RawName, StringComparer.Ordinal).First();
            return new GroupStats(set.Key, set.Count(), set.Count(static g => g.ItemCount == 0), set.Count(static g => g.ItemCount == 1), largest.RawName, largest.ItemCount);
        }).ToList();

        var items = db.Items.Where(item => item.SnapshotId == snapshotId);
        var duplicateSizes = await items.Where(static item => item.StreamKey != null)
            .GroupBy(static item => new { item.ContentType, item.StreamKey })
            .Where(static set => set.Count() > 1)
            .Select(static set => set.Count())
            .ToListAsync(cancellationToken);

        return new SnapshotAggregates(
            snapshotId,
            sourceName,
            snapshot.Status,
            snapshot.StartedUtc,
            snapshot.FinishedUtc,
            snapshot.AccountStatus,
            snapshot.AccountExpiresUtc,
            snapshot.AccountMaxConnections,
            sections,
            groupStats,
            await items.CountAsync(cancellationToken),
            await items.CountAsync(static item => item.ContentType == ContentType.Unknown, cancellationToken),
            await items.CountAsync(static item => item.ContentType == ContentType.Live && item.ContentTypeBasis == ContentTypeBasis.Defaulted, cancellationToken),
            await items.CountAsync(static item => item.DisplayTitleIsFallback, cancellationToken),
            await items.CountAsync(item => !db.ItemGroups.Any(link => link.ItemId == item.Id), cancellationToken),
            await items.CountAsync(static item => item.ContentType == ContentType.Live, cancellationToken),
            await items.CountAsync(static item => item.ContentType == ContentType.Live && item.TvgId == null, cancellationToken),
            await items.CountAsync(static item => item.LogoUrl == null, cancellationToken),
            duplicateSizes.Sum(static size => size - 1),
            await db.ImportWarnings.Where(item => item.SnapshotId == snapshotId).SumAsync(static item => item.Count, cancellationToken));
    }

    public async Task<IReadOnlyList<ReportGroup>> GetGroupsAsync(string snapshotId, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await db.CatalogGroups.AsNoTracking().Where(item => item.SnapshotId == snapshotId)
            .Select(item => new ReportGroup(item.Id, item.ContentType, item.RawName, item.ItemCount))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ReportItem>> GetItemsAsync(string snapshotId, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var firstGroups = await (
            from link in db.ItemGroups
            join item in db.Items on link.ItemId equals item.Id
            join grouping in db.CatalogGroups on link.GroupId equals grouping.Id
            where item.SnapshotId == snapshotId
            orderby grouping.Id
            select new { link.ItemId, grouping.RawName }).AsNoTracking().ToListAsync(cancellationToken);
        var groupByItem = new Dictionary<long, string>();
        foreach (var link in firstGroups)
        {
            groupByItem.TryAdd(link.ItemId, link.RawName);
        }

        var rows = await (
            from item in db.Items
            join derived in db.ItemDerived on item.Id equals derived.ItemId
            where item.SnapshotId == snapshotId
            select new { item.Id, item.ContentType, item.DisplayTitle, item.StreamKey, derived }).AsNoTracking().ToListAsync(cancellationToken);

        return rows.Select(row => new ReportItem(
            row.Id,
            row.ContentType,
            row.DisplayTitle,
            groupByItem.GetValueOrDefault(row.Id),
            row.StreamKey,
            new NameAnalysis(
                row.derived.BaseKey,
                row.derived.Prefix,
                row.derived.Quality,
                row.derived.TimeShiftHours,
                row.derived.Feed,
                row.derived.RegionTags?.Split(',') ?? [],
                [],
                row.derived.RulesVersion))).ToList();
    }
}
