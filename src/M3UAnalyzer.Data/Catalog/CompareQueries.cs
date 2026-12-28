using M3UAnalyzer.Data.Entities;
using M3UAnalyzer.Domain.Catalog;
using M3UAnalyzer.Domain.Imports;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace M3UAnalyzer.Data.Catalog;

public sealed record ComparableItem(long ItemId, ContentType ContentType, string Title, string? Group, string? TmdbId);

/// <summary>A stored answer, seen from the first source given.</summary>
public sealed record StoredDecision(string KeyA, string KeyB, bool Confirmed);

public sealed class CompareQueries(IDbContextFactory<AnalyzerDbContext> contextFactory, string connectionString)
{
    public async Task<IReadOnlyList<ComparableItem>> GetItemsAsync(string snapshotId, CancellationToken cancellationToken)
    {
        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT i.Id, i.ContentType, i.RawTitle, i.TvgName,
                   (SELECT g.RawName FROM ItemGroups ig JOIN CatalogGroups g ON g.Id = ig.GroupId WHERE ig.ItemId = i.Id ORDER BY g.Id LIMIT 1),
                   CASE WHEN json_valid(i.AttributesJson) THEN CAST(json_extract(i.AttributesJson, '$.tmdb') AS TEXT) END
            FROM Items i WHERE i.SnapshotId = $snapshot ORDER BY i.Ordinal;
            """;
        command.Parameters.AddWithValue("$snapshot", snapshotId);

        var items = new List<ComparableItem>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var title = reader.GetString(2);
            items.Add(new ComparableItem(
                reader.GetInt64(0),
                Enum.Parse<ContentType>(reader.GetString(1)),
                !string.IsNullOrWhiteSpace(title) ? title : reader.IsDBNull(3) ? string.Empty : reader.GetString(3),
                reader.IsDBNull(4) ? null : reader.GetString(4),
                reader.IsDBNull(5) ? null : reader.GetString(5)));
        }

        return items;
    }

    /// <summary>The sections that were really imported. The others are unknown, not empty.</summary>
    public async Task<IReadOnlySet<CatalogSection>> GetImportedSectionsAsync(string snapshotId, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await db.SnapshotSections.Where(item => item.SnapshotId == snapshotId && item.Status == SectionStatus.Ok)
            .Select(static item => item.Section)
            .ToHashSetAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<StoredDecision>> GetDecisionsAsync(string sourceA, string sourceB, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var rows = await db.MatchDecisions.AsNoTracking()
            .Where(item => (item.SourceAId == sourceA && item.SourceBId == sourceB) || (item.SourceAId == sourceB && item.SourceBId == sourceA))
            .OrderBy(static item => item.Id)
            .ToListAsync(cancellationToken);
        return rows.Select(row => row.SourceAId == sourceA
            ? new StoredDecision(row.KeyA, row.KeyB, row.Confirmed)
            : new StoredDecision(row.KeyB, row.KeyA, row.Confirmed)).ToList();
    }

    /// <summary>Stores, replaces or (with null) forgets the answer about one pair.</summary>
    public async Task SetDecisionAsync(string sourceA, string sourceB, string keyA, string keyB, bool? confirmed, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        await db.MatchDecisions
            .Where(item => (item.SourceAId == sourceA && item.SourceBId == sourceB && item.KeyA == keyA && item.KeyB == keyB)
                || (item.SourceAId == sourceB && item.SourceBId == sourceA && item.KeyA == keyB && item.KeyB == keyA))
            .ExecuteDeleteAsync(cancellationToken);
        if (confirmed is { } answer)
        {
            db.MatchDecisions.Add(new MatchDecisionEntity { SourceAId = sourceA, SourceBId = sourceB, KeyA = keyA, KeyB = keyB, Confirmed = answer });
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    public async Task ClearDecisionsAsync(string sourceA, string sourceB, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        await db.MatchDecisions
            .Where(item => (item.SourceAId == sourceA && item.SourceBId == sourceB) || (item.SourceAId == sourceB && item.SourceBId == sourceA))
            .ExecuteDeleteAsync(cancellationToken);
    }
}
