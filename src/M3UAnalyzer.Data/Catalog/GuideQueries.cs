using M3UAnalyzer.Domain.Epg;
using M3UAnalyzer.Domain.Imports;
using Microsoft.Data.Sqlite;

namespace M3UAnalyzer.Data.Catalog;

/// <param name="ChannelRow">Key into <see cref="StoredGuide.Channels"/>.</param>
public sealed record StoredGuideLink(long ChannelRow, GuideLinkRule Rule, bool Approximate);

/// <summary>The guide of one snapshot. Links are found by item id.</summary>
public sealed record StoredGuide(GuideFacts Facts, IReadOnlyDictionary<long, GuideChannelData> Channels, IReadOnlyDictionary<long, StoredGuideLink> Links);

/// <summary>The guide of a source's current catalog in a few numbers.</summary>
/// <param name="Status">Null when nobody tried to fetch it yet.</param>
/// <param name="ReadUtc">Null when no guide is stored.</param>
/// <param name="Linked">Live entries that surely have a guide channel. Approximate links are not counted.</param>
public sealed record GuideOverview(SectionStatus? Status, string? Error, DateTime? ReadUtc, int Channels, int Linked, int LiveEntries, bool CutOff);

/// <summary>What the stored guide says about one live entry.</summary>
/// <param name="ReadUtc">Null when no guide is stored: unknown, not empty.</param>
/// <param name="Channel">Null when no guide channel was found for the entry.</param>
public sealed record ItemGuide(DateTime? ReadUtc, GuideChannelData? Channel, GuideLinkRule? Rule, bool Approximate);

/// <summary>Reads the stored guide, and what linking a guide needs to know about the catalog.</summary>
public sealed class GuideQueries(string connectionString)
{
    /// <summary>The live entries of a snapshot, in playlist order.</summary>
    public async Task<IReadOnlyList<GuideCandidate>> GetCandidatesAsync(string snapshotId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(snapshotId);

        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT i.Id, i.RawTitle,
                   (SELECT g.RawName FROM ItemGroups ig JOIN CatalogGroups g ON g.Id = ig.GroupId WHERE ig.ItemId = i.Id ORDER BY g.Id LIMIT 1),
                   i.TvgId, i.TvgName
            FROM Items i WHERE i.SnapshotId = $snapshot AND i.ContentType = 'Live' ORDER BY i.Ordinal;
            """;
        command.Parameters.AddWithValue("$snapshot", snapshotId);

        var candidates = new List<GuideCandidate>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            candidates.Add(new GuideCandidate(reader.GetInt64(0), Text(reader, 1), Text(reader, 2), Text(reader, 3), Text(reader, 4)));
        }

        return candidates;
    }

    /// <summary>By source id. Sources without a catalog are left out.</summary>
    public async Task<IReadOnlyDictionary<string, GuideOverview>> GetOverviewsAsync(CancellationToken cancellationToken)
    {
        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT s.Id, e.Status, e.ErrorSummary, g.ReadUtc,
                   (SELECT COUNT(*) FROM GuideChannels c WHERE c.SnapshotId = s.CurrentSnapshotId),
                   (SELECT COUNT(*) FROM GuideChannels c JOIN GuideLinks l ON l.GuideChannelId = c.Id WHERE c.SnapshotId = s.CurrentSnapshotId AND l.Approximate = 0),
                   (SELECT COUNT(*) FROM Items i WHERE i.SnapshotId = s.CurrentSnapshotId AND i.ContentType = 'Live'),
                   COALESCE(g.Truncated, 0)
            FROM Sources s
            LEFT JOIN SnapshotSections e ON e.SnapshotId = s.CurrentSnapshotId AND e.Section = 'Epg'
            LEFT JOIN Guides g ON g.SnapshotId = s.CurrentSnapshotId
            WHERE s.CurrentSnapshotId IS NOT NULL;
            """;

        var overviews = new Dictionary<string, GuideOverview>(StringComparer.Ordinal);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            overviews.Add(reader.GetString(0), new GuideOverview(
                Text(reader, 1) is { } status ? Enum.Parse<SectionStatus>(status) : null,
                Text(reader, 2),
                reader.IsDBNull(3) ? null : DateTime.SpecifyKind(reader.GetDateTime(3), DateTimeKind.Utc),
                reader.GetInt32(4),
                reader.GetInt32(5),
                reader.GetInt32(6),
                reader.GetBoolean(7)));
        }

        return overviews;
    }

    /// <summary>Null when the entry does not exist or is not live.</summary>
    public async Task<ItemGuide?> GetItemGuideAsync(long itemId, CancellationToken cancellationToken)
    {
        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT g.ReadUtc, c.XmltvChannelId, c.Name, c.IsDeclared, c.Programmes, l.Rule, l.Approximate
            FROM Items i
            LEFT JOIN Guides g ON g.SnapshotId = i.SnapshotId
            LEFT JOIN GuideLinks l ON l.ItemId = i.Id
            LEFT JOIN GuideChannels c ON c.Id = l.GuideChannelId
            WHERE i.Id = $id AND i.ContentType = 'Live';
            """;
        command.Parameters.AddWithValue("$id", itemId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        DateTime? read = reader.IsDBNull(0) ? null : DateTime.SpecifyKind(reader.GetDateTime(0), DateTimeKind.Utc);
        return read is null || reader.IsDBNull(1)
            ? new ItemGuide(read, null, null, false)
            : new ItemGuide(
                read,
                new GuideChannelData(reader.GetString(1), reader.GetString(2), reader.GetBoolean(3), ProgrammePack.Unpack(reader.GetFieldValue<byte[]>(4))),
                Enum.Parse<GuideLinkRule>(reader.GetString(5)),
                reader.GetBoolean(6));
    }

    /// <summary>Null when no guide was stored with this snapshot: unknown, not empty.</summary>
    public async Task<StoredGuide?> GetGuideAsync(string snapshotId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(snapshotId);

        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        GuideFacts? facts = null;
        await ReadAsync(connection, "SELECT ReadUtc, Bytes, RawChannels, ParsedChannels, RawProgrammes, ParsedProgrammes, Truncated, UnusableProgrammes, FingerprintVersion FROM Guides WHERE SnapshotId = $snapshot;", snapshotId,
            reader => facts = new GuideFacts(
                DateTime.SpecifyKind(reader.GetDateTime(0), DateTimeKind.Utc),
                reader.GetInt64(1),
                new EpgParseStats(reader.GetInt32(2), reader.GetInt32(3), reader.GetInt32(4), reader.GetInt32(5), reader.GetBoolean(6)),
                reader.GetInt32(7),
                reader.GetInt32(8)),
            cancellationToken);
        if (facts is null)
        {
            return null;
        }

        var channels = new Dictionary<long, GuideChannelData>();
        await ReadAsync(connection, "SELECT Id, XmltvChannelId, Name, IsDeclared, Programmes FROM GuideChannels WHERE SnapshotId = $snapshot;", snapshotId,
            reader => channels.Add(reader.GetInt64(0), new GuideChannelData(reader.GetString(1), reader.GetString(2), reader.GetBoolean(3), ProgrammePack.Unpack(reader.GetFieldValue<byte[]>(4)))),
            cancellationToken);

        var links = new Dictionary<long, StoredGuideLink>();
        await ReadAsync(connection, "SELECT l.ItemId, l.GuideChannelId, l.Rule, l.Approximate FROM GuideLinks l JOIN GuideChannels c ON c.Id = l.GuideChannelId WHERE c.SnapshotId = $snapshot;", snapshotId,
            reader => links.Add(reader.GetInt64(0), new StoredGuideLink(reader.GetInt64(1), Enum.Parse<GuideLinkRule>(reader.GetString(2)), reader.GetBoolean(3))),
            cancellationToken);

        return new StoredGuide(facts, channels, links);
    }

    private static async Task ReadAsync(SqliteConnection connection, string sql, string snapshotId, Action<SqliteDataReader> row, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("$snapshot", snapshotId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            row(reader);
        }
    }

    private static string? Text(SqliteDataReader reader, int column) => reader.IsDBNull(column) ? null : reader.GetString(column);
}
