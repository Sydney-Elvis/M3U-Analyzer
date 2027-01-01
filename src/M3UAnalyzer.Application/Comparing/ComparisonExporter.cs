using System.Globalization;
using System.Text;
using M3UAnalyzer.Application.Guides;
using M3UAnalyzer.Domain.Security;

namespace M3UAnalyzer.Application.Comparing;

/// <summary>Writes a comparison as CSV, one line per title. It holds names and groups only: no logins and no addresses are stored to begin with.</summary>
public static class ComparisonExporter
{
    public static async Task<string> WriteAsync(Comparison comparison, string directory, DateTime nowUtc, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(comparison);
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);

        var names = comparison.Sides.Select(static side => side.Source.Name).ToList();
        var text = new StringBuilder();
        var header = new List<string?> { "Kind", "Name", "Result" };
        foreach (var name in names)
        {
            header.AddRange([$"Name in {name}", $"Group in {name}", $"Quality in {name}"]);
        }

        header.Add("Reasons");
        if (comparison.GuidesFrom is not null)
        {
            foreach (var name in names)
            {
                header.AddRange([$"Guide in {name}", $"Guide matched by in {name}", $"Longest gap in {name}", $"Guide reaches in {name}"]);
            }

            header.AddRange(["Guide result", "Guide agreement", "Guides measured from (UTC)"]);
        }

        Row(text, header);
        foreach (var row in comparison.Rows)
        {
            var cells = new List<string?> { ComparisonText.Kind(row.Row.Kind), row.Name, ComparisonText.Result(comparison, row) };
            for (var side = 0; side < names.Count; side++)
            {
                var work = row.Row.Cells[side];
                cells.AddRange(comparison.Sides[side].Knows(row.Row.Kind)
                    ? [work?.Name, work?.Group, ComparisonText.Quality(work)]
                    : ["unknown", "unknown", "unknown"]);
            }

            cells.Add(string.Join(" ", ComparisonText.Reasons(comparison, row)));
            if (comparison.GuidesFrom is { } at)
            {
                AddGuide(cells, comparison, row, at);
            }

            Row(text, cells);
        }

        Directory.CreateDirectory(directory);
        var file = Path.Combine(directory, $"comparison-{nowUtc.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}.csv");
        await File.WriteAllTextAsync(file, text.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), cancellationToken);
        return file;
    }

    private static void AddGuide(List<string?> cells, Comparison comparison, ComparedRow row, DateTimeOffset at)
    {
        for (var side = 0; side < comparison.Sides.Count; side++)
        {
            if (row.Guide is null || row.Row.Cells[side] is null)
            {
                cells.AddRange([null, null, null, null]);
            }
            else if (row.Guide.Cells[side] is not { } cell)
            {
                cells.AddRange(["Unknown", null, null, null]);
            }
            else if (cell.Rating is not { } rating)
            {
                cells.AddRange([GuideText.Unclear, null, null, null]);
            }
            else
            {
                cells.AddRange([GuideText.Rating(rating.Rating), cell.Rule is { } rule ? GuideText.Rule(rule) : null, GuideText.LongestGap(rating), GuideText.Reach(rating, at)]);
            }
        }

        cells.Add(ComparisonText.Guide(comparison, row));
        cells.Add(string.Join(" ", (row.Guide?.Agreements ?? []).Select(pair =>
            GuideText.Agreement(pair.Agreement, comparison.Sides[pair.First].Source.Name, comparison.Sides[pair.Second].Source.Name))));
        cells.Add(row.Guide is null ? null : at.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
    }

    private static void Row(StringBuilder text, IEnumerable<string?> cells) => text.AppendJoin(',', cells.Select(Cell)).Append("\r\n");

    /// <summary>Quotes a value. One that a spreadsheet would run as a formula is given a leading apostrophe.</summary>
    private static string Cell(string? value)
    {
        var safe = TextRedactor.Redact(value) ?? string.Empty;
        if (safe is ['=' or '+' or '-' or '@' or '\t' or '\r', ..])
        {
            safe = "'" + safe;
        }

        return "\"" + safe.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
    }
}
