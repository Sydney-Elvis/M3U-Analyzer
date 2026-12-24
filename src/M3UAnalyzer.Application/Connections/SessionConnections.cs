using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using M3UAnalyzer.Domain.Sources;

namespace M3UAnalyzer.Application.Connections;

/// <summary>Logins for this run of the app, by source id. Memory only: closing the app forgets them.</summary>
public sealed class SessionConnections
{
    private readonly ConcurrentDictionary<string, SourceConnection> _connections = new(StringComparer.Ordinal);

    public void Set(string sourceId, SourceConnection connection)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceId);
        ArgumentNullException.ThrowIfNull(connection);
        _connections[sourceId] = connection;
    }

    public bool TryGet(string sourceId, [NotNullWhen(true)] out SourceConnection? connection) => _connections.TryGetValue(sourceId, out connection);

    public bool Remove(string sourceId) => _connections.TryRemove(sourceId, out _);
}
