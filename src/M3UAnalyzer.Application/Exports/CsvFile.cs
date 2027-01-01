using System.Globalization;
using System.Text;
using M3UAnalyzer.Domain.Security;

namespace M3UAnalyzer.Application.Exports;

/// <summary>Writes CSV files that open well in a spreadsheet. Every value is redacted on its way out.</summary>
public static class CsvFile
{
    /// <summary>Such as "20261231-205527", in the time zone given.</summary>
    public static string Stamp(DateTimeOffset localNow) => localNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);

    /// <summary>Writes beside the file first, so that a failed export never leaves half a file under the final name.</summary>
    public static async Task<string> WriteAsync(string directory, string fileName, IEnumerable<IEnumerable<string?>> rows, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentNullException.ThrowIfNull(rows);

        Directory.CreateDirectory(directory);
        var file = Path.Combine(directory, fileName);
        var part = file + ".part";
        try
        {
            await using (var writer = new StreamWriter(part, append: false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), 1 << 16))
            {
                foreach (var row in rows)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    await writer.WriteAsync(string.Join(',', row.Select(Cell)) + "\r\n");
                }
            }

            File.Move(part, file, overwrite: true);
            return file;
        }
        catch
        {
            File.Delete(part);
            throw;
        }
    }

    /// <summary>A name a person gave, as part of a file name that every system accepts.</summary>
    public static string SafeName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var safe = string.Concat((TextRedactor.Redact(name) ?? string.Empty).Select(static letter => char.IsLetterOrDigit(letter) || letter is '-' or '_' ? letter : '-')).Trim('-');
        return safe.Length == 0 ? "source" : safe.Length <= 40 ? safe : safe[..40];
    }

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
