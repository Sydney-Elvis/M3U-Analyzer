using System.Globalization;
using System.Text;
using System.Text.Json;
using M3UAnalyzer.Domain.Catalog;
using Microsoft.Data.Sqlite;

namespace M3UAnalyzer.Data.Catalog;

/// <summary>The read side of browsing. Every value that came from a person or a provider is a parameter.</summary>
public sealed class CatalogQueries(string connectionString)
{
    public const int MaxPageSize = 200;
    public const int MaxGroupFilter = 5000;

    public async Task<PagedResult<CatalogListItem>> QueryAsync(CatalogQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var page = Math.Max(1, query.Page);
        var size = Math.Clamp(query.PageSize, 1, MaxPageSize);

        await using var connection = await OpenAsync(cancellationToken);

        await using var count = connection.CreateCommand();
        var where = BuildWhere(query, count);
        count.CommandText = $"SELECT COUNT(*) FROM Items i {where};";
        var total = Convert.ToInt32(await count.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture);

        await using var select = connection.CreateCommand();
        var selectWhere = BuildWhere(query, select);
        // Each section numbers its entries from zero, so type comes first or the sections interleave.
        var order = query.Sort == CatalogSort.Title
            ? "i.DisplayTitle COLLATE NOCASE, i.Ordinal"
            : "CASE i.ContentType WHEN 'Live' THEN 0 WHEN 'Vod' THEN 1 WHEN 'Series' THEN 2 ELSE 3 END, i.Ordinal";
        select.CommandText = $"""
            SELECT i.Id, i.Ordinal, i.ContentType, i.DisplayTitle,
                   COALESCE((SELECT group_concat(g.RawName, ' | ') FROM ItemGroups ig JOIN CatalogGroups g ON g.Id = ig.GroupId WHERE ig.ItemId = i.Id), ''),
                   i.TvgId, d.Quality
            FROM Items i LEFT JOIN ItemDerived d ON d.ItemId = i.Id
            {selectWhere}
            ORDER BY {order}
            LIMIT $limit OFFSET $offset;
            """;
        select.Parameters.AddWithValue("$limit", size);
        select.Parameters.AddWithValue("$offset", (long)(page - 1) * size);

        var items = new List<CatalogListItem>(size);
        await using var reader = await select.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            items.Add(new CatalogListItem(
                reader.GetInt64(0),
                reader.GetInt32(1),
                Enum.Parse<ContentType>(reader.GetString(2)),
                reader.GetString(3),
                reader.GetString(4),
                Text(reader, 5),
                Quality(reader, 6),
                items.Count % 2 == 1));
        }

        return new PagedResult<CatalogListItem>(items, total, page, size);
    }

    /// <summary>Groups of a snapshot by name, optionally of one content type.</summary>
    public async Task<IReadOnlyList<GroupListItem>> GetGroupsAsync(string snapshotId, ContentType? type, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, ContentType, RawName, ItemCount FROM CatalogGroups
            WHERE SnapshotId = $snapshot AND ($type IS NULL OR ContentType = $type)
            ORDER BY RawName COLLATE NOCASE, ContentType;
            """;
        command.Parameters.AddWithValue("$snapshot", snapshotId);
        command.Parameters.AddWithValue("$type", (object?)type?.ToString() ?? DBNull.Value);

        var groups = new List<GroupListItem>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            groups.Add(new GroupListItem(reader.GetInt64(0), Enum.Parse<ContentType>(reader.GetString(1)), reader.GetString(2), reader.GetInt32(3)));
        }

        return groups;
    }

    public async Task<ItemDetail?> GetItemAsync(long itemId, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);

        var groups = new List<string>();
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT g.RawName FROM ItemGroups ig JOIN CatalogGroups g ON g.Id = ig.GroupId WHERE ig.ItemId = $id ORDER BY g.Id;";
            command.Parameters.AddWithValue("$id", itemId);
            await using var names = await command.ExecuteReaderAsync(cancellationToken);
            while (await names.ReadAsync(cancellationToken))
            {
                groups.Add(names.GetString(0));
            }
        }

        await using var select = connection.CreateCommand();
        select.CommandText = """
            SELECT i.ContentType, i.ContentTypeBasis, i.RawTitle, i.DisplayTitle, i.DisplayTitleIsFallback, i.ProviderItemId,
                   i.TvgId, i.TvgName, i.Year, i.ContainerExtension, i.AttributesJson,
                   d.BaseKey, d.Prefix, d.Quality, d.TimeShiftHours, d.Feed, d.RegionTags
            FROM Items i LEFT JOIN ItemDerived d ON d.ItemId = i.Id
            WHERE i.Id = $id;
            """;
        select.Parameters.AddWithValue("$id", itemId);
        await using var reader = await select.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        var attributes = Text(reader, 10) is { } json ? JsonSerializer.Deserialize<Dictionary<string, string>>(json) : null;
        return new ItemDetail(
            itemId,
            Enum.Parse<ContentType>(reader.GetString(0)),
            Enum.Parse<ContentTypeBasis>(reader.GetString(1)),
            reader.GetString(2),
            reader.GetString(3),
            reader.GetBoolean(4),
            Text(reader, 5),
            Text(reader, 6),
            Text(reader, 7),
            Number(reader, 8),
            Text(reader, 9),
            groups,
            attributes ?? new Dictionary<string, string>(StringComparer.Ordinal),
            Text(reader, 11),
            Text(reader, 12),
            Quality(reader, 13),
            Number(reader, 14),
            Text(reader, 15),
            Text(reader, 16));
    }

    /// <summary>Every entry of a snapshot, in the provider's order.</summary>
    public async Task<IReadOnlyList<ExportItem>> GetExportItemsAsync(string snapshotId, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT i.Id, i.Ordinal, i.ContentType, i.ContentTypeBasis, i.RawTitle, i.DisplayTitle, i.TvgId, i.TvgName, i.Year, i.ContainerExtension,
                   i.AttributesJson, d.BaseKey, d.Prefix, d.Quality, d.TimeShiftHours, d.Feed, d.RegionTags
            FROM Items i LEFT JOIN ItemDerived d ON d.ItemId = i.Id
            WHERE i.SnapshotId = $snapshot ORDER BY i.Ordinal, i.Id;
            """;
        command.Parameters.AddWithValue("$snapshot", snapshotId);

        var none = new Dictionary<string, string>(StringComparer.Ordinal);
        var items = new List<ExportItem>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            items.Add(new ExportItem(
                reader.GetInt64(0),
                reader.GetInt32(1),
                Enum.Parse<ContentType>(reader.GetString(2)),
                Enum.Parse<ContentTypeBasis>(reader.GetString(3)),
                reader.GetString(4),
                reader.GetString(5),
                Text(reader, 6),
                Text(reader, 7),
                Number(reader, 8),
                Text(reader, 9),
                (Text(reader, 10) is { } json ? JsonSerializer.Deserialize<Dictionary<string, string>>(json) : null) ?? none,
                Text(reader, 11),
                Text(reader, 12),
                Quality(reader, 13),
                Number(reader, 14),
                Text(reader, 15),
                Text(reader, 16)));
        }

        return items;
    }

    /// <summary>Which entry is in which group. An entry can be in several.</summary>
    public async Task<IReadOnlyList<GroupLink>> GetGroupLinksAsync(string snapshotId, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT ig.GroupId, ig.ItemId FROM ItemGroups ig JOIN CatalogGroups g ON g.Id = ig.GroupId WHERE g.SnapshotId = $snapshot ORDER BY ig.GroupId, ig.ItemId;";
        command.Parameters.AddWithValue("$snapshot", snapshotId);

        var links = new List<GroupLink>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            links.Add(new GroupLink(reader.GetInt64(0), reader.GetInt64(1)));
        }

        return links;
    }

    private static string BuildWhere(CatalogQuery query, SqliteCommand command)
    {
        var where = new StringBuilder("WHERE i.SnapshotId = $snapshot");
        command.Parameters.AddWithValue("$snapshot", query.SnapshotId);

        if (query.ContentType is { } type)
        {
            where.Append(" AND i.ContentType = $type");
            command.Parameters.AddWithValue("$type", type.ToString());
        }

        if (query.GroupIds is { Count: > 0 } ids)
        {
            var names = new List<string>();
            foreach (var id in ids.Take(MaxGroupFilter))
            {
                var name = "$g" + names.Count.ToString(CultureInfo.InvariantCulture);
                names.Add(name);
                command.Parameters.AddWithValue(name, id);
            }

            where.Append(query.ExcludeGroups ? " AND NOT EXISTS" : " AND EXISTS")
                .Append(" (SELECT 1 FROM ItemGroups f WHERE f.ItemId = i.Id AND f.GroupId IN (")
                .AppendJoin(',', names)
                .Append("))");
        }

        if (FtsQueryBuilder.Build(query.Text) is { } match)
        {
            where.Append(" AND i.Id IN (SELECT rowid FROM ItemSearch WHERE ItemSearch MATCH $match)");
            command.Parameters.AddWithValue("$match", match);
        }

        if (query.Quality is { } quality)
        {
            where.Append(" AND EXISTS (SELECT 1 FROM ItemDerived q WHERE q.ItemId = i.Id AND q.Quality = $quality)");
            command.Parameters.AddWithValue("$quality", quality.ToString());
        }

        return where.ToString();
    }

    private async Task<SqliteConnection> OpenAsync(CancellationToken cancellationToken)
    {
        var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        return connection;
    }

    private static string? Text(SqliteDataReader reader, int column) => reader.IsDBNull(column) ? null : reader.GetString(column);

    private static int? Number(SqliteDataReader reader, int column) => reader.IsDBNull(column) ? null : reader.GetInt32(column);

    private static VideoQuality Quality(SqliteDataReader reader, int column) =>
        reader.IsDBNull(column) ? VideoQuality.Unknown : Enum.Parse<VideoQuality>(reader.GetString(column));
}
