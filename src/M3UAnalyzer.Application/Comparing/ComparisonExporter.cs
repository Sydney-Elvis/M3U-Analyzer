using System.Globalization;
using System.Text;
using M3UAnalyzer.Analysis.Matching;
using M3UAnalyzer.Domain.Security;

namespace M3UAnalyzer.Application.Comparing;

/// <summary>Writes a comparison as CSV. It holds names and groups only: no logins and no addresses are stored to begin with.</summary>
public static class ComparisonExporter
{
    public static async Task<string> WriteAsync(Comparison comparison, string directory, DateTime nowUtc, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(comparison);
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);

        var nameA = comparison.A.Source.Name;
        var nameB = comparison.B.Source.Name;
        var text = new StringBuilder();
        Row(text, "Kind", "Result", $"Name in {nameA}", $"Name in {nameB}", $"Quality in {nameA}", $"Quality in {nameB}", $"Group in {nameA}", $"Group in {nameB}", "Reason");
        foreach (var match in comparison.Matches.OrderBy(static m => m.Kind).ThenBy(static m => m.Level).ThenBy(static m => (m.A ?? m.B)!.Name, StringComparer.OrdinalIgnoreCase))
        {
            Row(text, ComparisonText.Kind(match.Kind), ComparisonText.Level(match.Level, nameA, nameB), match.A?.Name, match.B?.Name,
                ComparisonText.Quality(match.A), ComparisonText.Quality(match.B), match.A?.Group, match.B?.Group, match.Reason);
        }

        Directory.CreateDirectory(directory);
        var file = Path.Combine(directory, $"comparison-{nowUtc.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}.csv");
        await File.WriteAllTextAsync(file, text.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), cancellationToken);
        return file;
    }

    private static void Row(StringBuilder text, params string?[] cells) => text.AppendJoin(',', cells.Select(Cell)).Append("\r\n");

    /// <summary>Quotes a value. One that a spreadsheet would run as a formula is given a leading apostrophe.</summary>
    private static string Cell(string? value)
    {
        var safe = TextRedactor.Redact(value) ?? string.Empty;
        if (safe.Length > 0 && safe[0] is '=' or '+' or '-' or '@' or '\t' or '\r')
        {
            safe = "'" + safe;
        }

        return "\"" + safe.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
    }
}
