namespace M3UAnalyzer.Application.Exports;

/// <summary>What the person is told when an export ends.</summary>
/// <param name="File">The file to show in its folder. Null when the export failed.</param>
public sealed record ExportNotice(string Title, string Message, string? File)
{
    public static ExportNotice Done(string what, params IReadOnlyList<string> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        return new ExportNotice(
            "Export finished",
            $"{what}\n\n{string.Join('\n', files.Select(Path.GetFileName))}\n\nFolder: {Path.GetDirectoryName(files[0])}",
            files[0]);
    }

    public static ExportNotice Failed(string folder) =>
        new("Export failed", $"The file could not be written. Check that there is room and that this folder can be used:\n{folder}", null);
}
