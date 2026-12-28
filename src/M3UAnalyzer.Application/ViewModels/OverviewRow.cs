namespace M3UAnalyzer.Application.ViewModels;

/// <summary>One number of the Overview page, with a cell for every column.</summary>
public sealed class OverviewRow(string key, string title, string description, bool isHeading, bool shaded)
{
    public string Key { get; } = key;

    public string Title { get; } = title;

    public string Description { get; } = description;

    public bool IsHeading { get; } = isHeading;

    public bool Shaded { get; } = shaded;

    public IReadOnlyList<OverviewCell> Cells { get; } = Enumerable.Range(0, OverviewViewModel.MaxColumns).Select(static _ => new OverviewCell()).ToList();

    internal static OverviewRow Heading(string title) => new(title, title, string.Empty, true, false);
}

public sealed class OverviewCell : ObservableObject
{
    private string _text = string.Empty;
    private string? _detail;

    public string Text { get => _text; private set => Set(ref _text, value); }

    /// <summary>Examples or the reason, one per line. Null when there is nothing to add.</summary>
    public string? Detail { get => _detail; private set => Set(ref _detail, value); }

    internal void Set(string text, string? detail)
    {
        Text = text;
        Detail = detail;
    }
}
