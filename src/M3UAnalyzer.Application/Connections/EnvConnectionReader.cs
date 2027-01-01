using M3UAnalyzer.Domain.Sources;

namespace M3UAnalyzer.Application.Connections;

/// <summary>Connections read from a .env file. <see cref="Problems"/> gives line numbers but never shows values.</summary>
public sealed record EnvConnections(IReadOnlyList<SourceConnection> Connections, IReadOnlyList<string> Problems);

/// <summary>
/// Reads the .env file in a folder. Each source is a [source] line followed by setting=value lines.
/// A # or ; starts a comment only at the start of a line, because passwords may contain both. The file is never written.
/// </summary>
public static class EnvConnectionReader
{
    private static readonly HashSet<string> Settings =
        new(["name", "type", "url", "file", "username", "password", "epg_url", "epg_file", "local", "vod", "series", "enabled"], StringComparer.OrdinalIgnoreCase);

    public static EnvConnections Load(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        var file = Path.Combine(directory, ".env");
        string[] lines;
        try
        {
            if (!File.Exists(file))
            {
                return new EnvConnections([], []);
            }

            lines = File.ReadAllLines(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new EnvConnections([], ["The .env file could not be read."]);
        }

        var problems = new List<string>();
        var connections = new List<SourceConnection>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (line, values) in Parse(lines, problems))
        {
            try
            {
                if (!GetFlag(values, "enabled", true))
                {
                    continue;
                }

                var connection = Read(values);
                if (names.Add(connection.Name))
                {
                    connections.Add(connection);
                }
                else
                {
                    problems.Add($"Source at line {line}: another source already uses this name.");
                }
            }
            catch (SourceValidationException ex)
            {
                problems.Add($"Source at line {line}: {ex.Message}");
            }
        }

        return new EnvConnections(connections, problems);
    }

    /// <summary>Splits the file into its [source] blocks, each with the line it starts on.</summary>
    private static List<(int Line, Dictionary<string, string> Values)> Parse(string[] lines, List<string> problems)
    {
        var blocks = new List<(int Line, Dictionary<string, string> Values)>();
        Dictionary<string, string>? current = null;
        for (var index = 0; index < lines.Length; index++)
        {
            var text = lines[index].Trim();
            var number = index + 1;
            if (text.Length == 0 || text[0] is '#' or ';')
            {
                continue;
            }

            if (text.Equals("[source]", StringComparison.OrdinalIgnoreCase))
            {
                current = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                blocks.Add((number, current));
                continue;
            }

            var equals = text.IndexOf('=', StringComparison.Ordinal);
            var key = equals > 0 ? text[..equals].Trim() : string.Empty;
            if (current is null)
            {
                problems.Add($"Line {number}: start each source with a [source] line.");
                break;
            }

            if (!Settings.Contains(key))
            {
                problems.Add($"Line {number}: not a setting this app knows.");
                continue;
            }

            var value = text[(equals + 1)..].Trim();
            current[key] = value.Length >= 2 && value[0] == '"' && value[^1] == '"' ? value[1..^1] : value;
        }

        return blocks;
    }

    private static SourceConnection Read(Dictionary<string, string> values)
    {
        var name = values.GetValueOrDefault("name");
        var local = GetFlag(values, "local", false);
        var connection = values.GetValueOrDefault("type")?.ToLowerInvariant() switch
        {
            "xtream" => SourceConnection.ForXtream(
                name,
                values.GetValueOrDefault("url"),
                values.GetValueOrDefault("username"),
                values.GetValueOrDefault("password"),
                GetFlag(values, "vod", true),
                GetFlag(values, "series", true),
                local),
            "m3u" => SourceConnection.ForPlaylistUrl(name, values.GetValueOrDefault("url"), local),
            "file" => SourceConnection.ForPlaylistFile(name, values.GetValueOrDefault("file")),
            _ => throw new SourceValidationException("type must be xtream, m3u or file."),
        };
        return connection.WithGuide(values.GetValueOrDefault("epg_url"), values.GetValueOrDefault("epg_file"));
    }

    private static bool GetFlag(Dictionary<string, string> values, string key, bool defaultValue) =>
        values.GetValueOrDefault(key)?.ToLowerInvariant() switch
        {
            null or "" => defaultValue,
            "true" or "yes" or "1" => true,
            "false" or "no" or "0" => false,
            _ => throw new SourceValidationException("enabled, local, vod and series must be true or false."),
        };
}
