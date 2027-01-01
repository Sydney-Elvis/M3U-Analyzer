using M3UAnalyzer.Application.Comparing;
using M3UAnalyzer.Domain.Sources;

namespace M3UAnalyzer.Application.ViewModels;

/// <summary>A source that can be ticked for comparing.</summary>
public sealed class SourceChoice(SourceSummary source, bool isChosen, Action changed) : ObservableObject
{
    private bool _isChosen = isChosen;

    public SourceSummary Source { get; } = source;

    public string Name => Source.Name;

    public bool IsChosen
    {
        get => _isChosen;
        set
        {
            if (Set(ref _isChosen, value))
            {
                changed();
            }
        }
    }
}

/// <summary>The heading of one of the four columns.</summary>
public sealed class CompareColumn : ObservableObject
{
    private string _name = string.Empty;

    public string Name
    {
        get => _name;
        internal set
        {
            if (Set(ref _name, value))
            {
                Raise(nameof(IsUsed));
            }
        }
    }

    public bool IsUsed => _name.Length > 0;
}

/// <param name="Open">What happens when the number is opened. Null when there is nothing behind it.</param>
public sealed record TotalCell(string Text, bool IsUsed, Func<Task>? Open)
{
    public bool CanOpen => Open is not null;

    public bool IsPlain => Open is null;
}

public sealed record TotalRow(string Label, string Description, IReadOnlyList<TotalCell> Cells, bool IsHeading, bool Shaded);

/// <param name="Text">Quality, or what is known instead.</param>
public sealed record CompareCell(string Text, string Detail, bool IsUsed);

public sealed record CompareRow(string Kind, string Name, string Result, IReadOnlyList<CompareCell> Cells, bool Shaded, ComparedRow Row);

/// <summary>A reason for a row, and the two works an answer about it is for.</summary>
/// <param name="Answer">What the person said before: true for the same, false for not the same, null for nothing.</param>
public sealed record LinkRow(string Text, int First, string FirstKey, int Second, string SecondKey, bool? Answer, bool Shaded);
