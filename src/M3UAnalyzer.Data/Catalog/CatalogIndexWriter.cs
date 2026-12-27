using System.Globalization;
using M3UAnalyzer.Domain.Catalog;
using Microsoft.Data.Sqlite;

namespace M3UAnalyzer.Data.Catalog;

/// <summary>Builds the derived names and the search index of one snapshot, all or nothing.</summary>
public sealed class CatalogIndexWriter(string connectionString)
{
    /// <summary>True when the snapshot has items and none of them has been read yet, or the rules changed.</summary>
    public async Task<bool> NeedsIndexAsync(string snapshotId, int rulesVersion, CancellationToken cancellationToken)
    {
        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT EXISTS (SELECT 1 FROM Items i LEFT JOIN ItemDerived d ON d.ItemId = i.Id
                           WHERE i.SnapshotId = $snapshot AND (d.ItemId IS NULL OR d.RulesVersion <> $rules));
            """;
        command.Parameters.AddWithValue("$snapshot", snapshotId);
        command.Parameters.AddWithValue("$rules", rulesVersion);
        return Convert.ToInt64(await command.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture) == 1;
    }

    public async Task IndexAsync(string snapshotId, Func<string, NameAnalysis> analyze, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(snapshotId);
        ArgumentNullException.ThrowIfNull(analyze);

        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);

        await ExecuteAsync(connection, transaction, "DELETE FROM ItemSearch WHERE rowid IN (SELECT Id FROM Items WHERE SnapshotId = $snapshot);", snapshotId, cancellationToken);
        await ExecuteAsync(connection, transaction, "DELETE FROM ItemDerived WHERE SnapshotId = $snapshot;", snapshotId, cancellationToken);

        var names = new List<(long Id, string Name)>();
        await using (var select = connection.CreateCommand())
        {
            select.Transaction = transaction;
            select.CommandText = "SELECT Id, RawTitle, TvgName FROM Items WHERE SnapshotId = $snapshot;";
            select.Parameters.AddWithValue("$snapshot", snapshotId);
            await using var reader = await select.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                var title = reader.GetString(1);
                var name = !string.IsNullOrWhiteSpace(title) ? title : reader.IsDBNull(2) ? string.Empty : reader.GetString(2);
                names.Add((reader.GetInt64(0), name));
            }
        }

        await using (var insert = connection.CreateCommand())
        {
            insert.Transaction = transaction;
            insert.CommandText = """
                INSERT INTO ItemDerived (ItemId, SnapshotId, RulesVersion, BaseKey, Prefix, Quality, TimeShiftHours, Feed, RegionTags)
                VALUES ($id, $snapshot, $rules, $base, $prefix, $quality, $shift, $feed, $regions);
                """;
            var id = insert.Parameters.Add("$id", SqliteType.Integer);
            insert.Parameters.AddWithValue("$snapshot", snapshotId);
            var rules = insert.Parameters.Add("$rules", SqliteType.Integer);
            var baseKey = insert.Parameters.Add("$base", SqliteType.Text);
            var prefix = insert.Parameters.Add("$prefix", SqliteType.Text);
            var quality = insert.Parameters.Add("$quality", SqliteType.Text);
            var shift = insert.Parameters.Add("$shift", SqliteType.Integer);
            var feed = insert.Parameters.Add("$feed", SqliteType.Text);
            var regions = insert.Parameters.Add("$regions", SqliteType.Text);
            foreach (var item in names)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var analysis = analyze(item.Name);
                id.Value = item.Id;
                rules.Value = analysis.RulesVersion;
                baseKey.Value = analysis.BaseKey;
                prefix.Value = (object?)analysis.Prefix ?? DBNull.Value;
                quality.Value = analysis.Quality.ToString();
                shift.Value = (object?)analysis.TimeShiftHours ?? DBNull.Value;
                feed.Value = (object?)analysis.Feed ?? DBNull.Value;
                regions.Value = analysis.RegionTags.Count == 0 ? DBNull.Value : string.Join(',', analysis.RegionTags);
                await insert.ExecuteNonQueryAsync(cancellationToken);
            }
        }

        await ExecuteAsync(
            connection,
            transaction,
            """
            INSERT INTO ItemSearch (rowid, Title, TvgName, Groups, BaseKey)
            SELECT i.Id, i.DisplayTitle, COALESCE(i.TvgName, ''),
                   COALESCE((SELECT group_concat(g.RawName, ' | ') FROM ItemGroups ig JOIN CatalogGroups g ON g.Id = ig.GroupId WHERE ig.ItemId = i.Id), ''),
                   COALESCE(d.BaseKey, '')
            FROM Items i LEFT JOIN ItemDerived d ON d.ItemId = i.Id
            WHERE i.SnapshotId = $snapshot;
            """,
            snapshotId,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
    }

    private static async Task ExecuteAsync(SqliteConnection connection, SqliteTransaction transaction, string sql, string snapshotId, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        command.Parameters.AddWithValue("$snapshot", snapshotId);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
