namespace M3UAnalyzer.Data.Catalog;

public static class FtsQueryBuilder
{
    public const int MaxTokens = 8;

    /// <summary>
    /// Turns free text into a safe FTS5 query: each word, with double quotes removed, becomes a quoted prefix
    /// and all of them must match. Null when no word remains.
    /// </summary>
    public static string? Build(string? userInput)
    {
        var tokens = (userInput ?? string.Empty)
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(static token => token.Replace("\"", string.Empty, StringComparison.Ordinal))
            .Where(static token => token.Length > 0)
            .Take(MaxTokens)
            .Select(static token => $"\"{token}\"*")
            .ToArray();
        return tokens.Length == 0 ? null : string.Join(' ', tokens);
    }
}
