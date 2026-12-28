using System.Globalization;
using M3UAnalyzer.Domain.Sources;
using M3Undle.Core;
using M3Undle.Core.Env;

namespace M3UAnalyzer.Application.Connections;

/// <summary>Connections read from a .env file. <see cref="Problems"/> names settings but never shows their values.</summary>
public sealed record EnvConnections(IReadOnlyList<SourceConnection> Connections, IReadOnlyList<string> Problems);

/// <summary>Reads SOURCE1_… to SOURCE20_… from the .env file in a folder. The file is never written.</summary>
public static class EnvConnectionReader
{
    public const int MaxSources = 20;

    public static EnvConnections Load(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        IReadOnlyDictionary<string, string> values;
        try
        {
            values = EnvFileLoader.LoadFromDirectory(directory);
        }
        catch (CoreException)
        {
            return new EnvConnections([], ["The .env file could not be read."]);
        }

        var connections = new List<SourceConnection>();
        var problems = new List<string>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var number = 1; number <= MaxSources; number++)
        {
            var prefix = $"SOURCE{number.ToString(CultureInfo.InvariantCulture)}_";
            if (!values.Keys.Any(key => key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            try
            {
                var connection = Read(values, prefix);
                if (names.Add(connection.Name))
                {
                    connections.Add(connection);
                }
                else
                {
                    problems.Add($"{prefix}NAME: another source already uses this name.");
                }
            }
            catch (SourceValidationException ex)
            {
                problems.Add($"{prefix}*: {ex.Message}");
            }
        }

        return new EnvConnections(connections, problems);
    }

    private static SourceConnection Read(IReadOnlyDictionary<string, string> values, string prefix)
    {
        var name = Get(values, prefix + "NAME");
        var local = GetFlag(values, prefix + "LOCAL", false);
        var connection = Get(values, prefix + "TYPE")?.ToLowerInvariant() switch
        {
            "xtream" => SourceConnection.ForXtream(
                name,
                Get(values, prefix + "URL"),
                Get(values, prefix + "USERNAME"),
                Get(values, prefix + "PASSWORD"),
                GetFlag(values, prefix + "VOD", true),
                GetFlag(values, prefix + "SERIES", true),
                local),
            "m3u" => SourceConnection.ForPlaylistUrl(name, Get(values, prefix + "URL"), local),
            "file" => SourceConnection.ForPlaylistFile(name, Get(values, prefix + "FILE")),
            _ => throw new SourceValidationException("TYPE must be xtream, m3u or file."),
        };
        return connection.WithGuide(Get(values, prefix + "EPG_URL"), Get(values, prefix + "EPG_FILE"));
    }

    private static string? Get(IReadOnlyDictionary<string, string> values, string key)
    {
        if (!values.TryGetValue(key, out var value))
        {
            return null;
        }

        return value.Length >= 2 && value[0] == '"' && value[^1] == '"' ? value[1..^1] : value;
    }

    private static bool GetFlag(IReadOnlyDictionary<string, string> values, string key, bool defaultValue) =>
        Get(values, key)?.ToLowerInvariant() switch
        {
            null or "" => defaultValue,
            "true" or "yes" or "1" => true,
            "false" or "no" or "0" => false,
            _ => throw new SourceValidationException("LOCAL, VOD and SERIES must be true or false."),
        };
}
