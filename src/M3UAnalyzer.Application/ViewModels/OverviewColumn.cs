using System.Collections.ObjectModel;
using M3UAnalyzer.Application.Catalog;
using M3UAnalyzer.Domain.Sources;

namespace M3UAnalyzer.Application.ViewModels;

/// <summary>One source on the Overview page.</summary>
public sealed class OverviewColumn : ObservableObject
{
    private readonly OverviewViewModel _owner;
    private SourceSummary? _source;
    private bool _canChoose;
    private bool _failed;
    private string _step = string.Empty;

    internal OverviewColumn(OverviewViewModel owner) => _owner = owner;

    /// <summary>What the column can show.</summary>
    public ObservableCollection<SourceSummary> Choices => _owner.Sources;

    public SourceSummary? Source
    {
        get => _source;
        set
        {
            // A picker sets null while its list is being replaced.
            if (value is not null && value.Id != _source?.Id)
            {
                _ = _owner.ChooseAsync(this, value);
            }
        }
    }

    public string Name => _source?.Name ?? string.Empty;

    /// <summary>With more sources than columns, the name becomes a choice.</summary>
    public bool CanChoose => _canChoose && _source is not null;

    public bool HasFixedName => !_canChoose && _source is not null;

    /// <summary>When it was imported, or what is happening.</summary>
    public string State => Report?.Overview.Freshness ?? _step;

    /// <summary>True when the chosen row has something behind this column's number.</summary>
    public bool CanOpen => _owner.CanOpen(this);

    public string OpenText => $"Open in {Name}";

    internal void RefreshOpen()
    {
        Raise(nameof(CanOpen));
        Raise(nameof(OpenText));
    }

    internal CatalogReport? Report { get; private set; }

    internal string EmptyText => _source is null ? string.Empty : _failed ? "Not available" : "…";

    internal string Step
    {
        set
        {
            _step = value;
            Raise(nameof(State));
        }
    }

    internal void Show(SourceSummary? source, CatalogReport? report, bool canChoose)
    {
        _source = source;
        _canChoose = canChoose;
        _failed = false;
        _step = source is null ? string.Empty : "Waiting…";
        Report = report;
        RaiseAll();
    }

    internal void Finish(CatalogReport? report, string problem)
    {
        Report = report;
        _failed = report is null;
        _step = problem;
        Raise(nameof(State));
    }

    private void RaiseAll()
    {
        Raise(nameof(Source));
        Raise(nameof(Name));
        Raise(nameof(CanChoose));
        Raise(nameof(HasFixedName));
        Raise(nameof(State));
    }
}
