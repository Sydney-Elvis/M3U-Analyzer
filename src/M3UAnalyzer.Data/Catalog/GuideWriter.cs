using M3UAnalyzer.Domain.Epg;
using M3UAnalyzer.Domain.Security;
using Microsoft.Data.Sqlite;

namespace M3UAnalyzer.Data.Catalog;

/// <summary>Stores the guide of one snapshot in place of the one it had. All or nothing: a failure leaves what was there.</summary>
public sealed class GuideWriter(string connectionString)
{
    public async Task WriteAsync(string snapshotId, GuideFacts facts, IReadOnlyList<GuideChannelData> channels, IReadOnlyList<GuideLink> links, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(snapshotId);
        ArgumentNullException.ThrowIfNull(facts);
        ArgumentNullException.ThrowIfNull(channels);
        ArgumentNullException.ThrowIfNull(links);

        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);

        await using (var command = Command(connection, transaction, """
            DELETE FROM GuideLinks WHERE GuideChannelId IN (SELECT Id FROM GuideChannels WHERE SnapshotId = $snapshot);
            DELETE FROM GuideChannels WHERE SnapshotId = $snapshot;
            DELETE FROM Guides WHERE SnapshotId = $snapshot;
            """))
        {
            command.Parameters.AddWithValue("$snapshot", snapshotId);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await using (var command = Command(connection, transaction, """
            INSERT INTO Guides (SnapshotId, ReadUtc, Bytes, RawChannels, ParsedChannels, RawProgrammes, ParsedProgrammes, UnusableProgrammes, Truncated, FingerprintVersion)
            VALUES ($snapshot, $read, $bytes, $rawChannels, $channels, $rawProgrammes, $programmes, $unusable, $truncated, $version);
            """))
        {
            command.Parameters.AddWithValue("$snapshot", snapshotId);
            command.Parameters.AddWithValue("$read", facts.ReadUtc);
            command.Parameters.AddWithValue("$bytes", facts.Bytes);
            command.Parameters.AddWithValue("$rawChannels", facts.Stats.RawChannelElements);
            command.Parameters.AddWithValue("$channels", facts.Stats.ParsedChannels);
            command.Parameters.AddWithValue("$rawProgrammes", facts.Stats.RawProgrammeElements);
            command.Parameters.AddWithValue("$programmes", facts.Stats.ParsedProgrammes);
            command.Parameters.AddWithValue("$unusable", facts.UnusableProgrammes);
            command.Parameters.AddWithValue("$truncated", facts.Stats.DocumentTruncated);
            command.Parameters.AddWithValue("$version", facts.FingerprintVersion);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        var rows = new Dictionary<string, long>(StringComparer.Ordinal);
        await using (var command = Command(connection, transaction, """
            INSERT INTO GuideChannels (SnapshotId, XmltvChannelId, Name, IsDeclared, Programmes)
            VALUES ($snapshot, $id, $name, $declared, $programmes) RETURNING Id;
            """))
        {
            command.Parameters.AddWithValue("$snapshot", snapshotId);
            var id = command.Parameters.Add("$id", SqliteType.Text);
            var name = command.Parameters.Add("$name", SqliteType.Text);
            var declared = command.Parameters.Add("$declared", SqliteType.Integer);
            var programmes = command.Parameters.Add("$programmes", SqliteType.Blob);
            foreach (var channel in channels)
            {
                cancellationToken.ThrowIfCancellationRequested();
                // Both come from the provider and could hold an address.
                id.Value = TextRedactor.Redact(channel.XmltvChannelId);
                name.Value = TextRedactor.Redact(channel.Name);
                declared.Value = channel.IsDeclared;
                programmes.Value = ProgrammePack.Pack(channel.Programmes);
                rows.Add(channel.XmltvChannelId, (long)(await command.ExecuteScalarAsync(cancellationToken))!);
            }
        }

        await using (var command = Command(connection, transaction, "INSERT INTO GuideLinks (ItemId, GuideChannelId, Rule, Approximate) VALUES ($item, $channel, $rule, $approximate);"))
        {
            var item = command.Parameters.Add("$item", SqliteType.Integer);
            var channel = command.Parameters.Add("$channel", SqliteType.Integer);
            var rule = command.Parameters.Add("$rule", SqliteType.Text);
            var approximate = command.Parameters.Add("$approximate", SqliteType.Integer);
            foreach (var link in links)
            {
                cancellationToken.ThrowIfCancellationRequested();
                item.Value = link.ItemId;
                channel.Value = rows[link.GuideChannelId];
                rule.Value = link.Rule.ToString();
                approximate.Value = link.Approximate;
                await command.ExecuteNonQueryAsync(cancellationToken);
            }
        }

        await transaction.CommitAsync(cancellationToken);
    }

    private static SqliteCommand Command(SqliteConnection connection, SqliteTransaction transaction, string sql)
    {
        var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        return command;
    }
}
