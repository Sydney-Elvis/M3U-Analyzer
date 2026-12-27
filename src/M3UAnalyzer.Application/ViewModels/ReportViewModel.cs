using System.Collections.ObjectModel;
using M3UAnalyzer.Analysis.Presentation;
using M3UAnalyzer.Analysis.Quality;
using M3UAnalyzer.Application.Catalog;
using M3UAnalyzer.Data.Sources;
using M3UAnalyzer.Domain.Sources;

namespace M3UAnalyzer.Application.ViewModels;

public sealed record ReportRow(string Title, string Value, string Definition, string Samples, bool Shaded);

/// <summary>Overview and quality findings of one source.</summary>
public sealed class ReportViewModel(SourceRepository sources, ReportService reports) : ObservableObject
{
    private SourceSummary? _source;
    private string? _shownSnapshot;
    private string _status = "Choose a source.";

    public ObservableCollection<SourceSummary> Sources { get; } = [];

    public ObservableCollection<ReportRow> Rows { get; } = [];

    public string Status { get => _status; private set => Set(ref _status, value); }

    public SourceSummary? Source
    {
        get => _source;
        set
        {
            if (value is not null && value != _source)
            {
                _ = SelectSourceAsync(value);
            }
        }
    }

    public async Task RefreshAsync()
    {
        try
        {
            await ReloadAsync();
        }
        catch (Exception exception)
        {
            Status = $"Unexpected error ({exception.GetType().Name}).";
        }
    }

    private async Task ReloadAsync()
    {
        var all = await Task.Run(() => sources.ListAsync(CancellationToken.None));
        var withCatalog = all.Where(static source => source.CurrentSnapshotId is not null).ToList();
        Sources.Clear();
        foreach (var source in withCatalog)
        {
            Sources.Add(source);
        }

        var keep = withCatalog.FirstOrDefault(source => source.Id == _source?.Id) ?? withCatalog.FirstOrDefault();
        if (keep is null)
        {
            _source = null;
            _shownSnapshot = null;
            Rows.Clear();
            Status = "Import a source first.";
            Raise(nameof(Source));
        }
        else if (keep.CurrentSnapshotId != _shownSnapshot)
        {
            await SelectSourceAsync(keep);
        }
        else
        {
            _source = keep;
            Raise(nameof(Source));
        }
    }

    public async Task SelectSourceAsync(SourceSummary source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (source.CurrentSnapshotId is not { } snapshotId)
        {
            return;
        }

        _source = source;
        _shownSnapshot = snapshotId;
        Raise(nameof(Source));
        Rows.Clear();
        Status = "Loading…";
        try
        {
            var progress = new Progress<string>(step =>
            {
                if (Rows.Count == 0 && _shownSnapshot == snapshotId)
                {
                    Status = step + "…";
                }
            });
            var report = await Task.Run(() => reports.BuildAsync(snapshotId, progress, CancellationToken.None));
            if (report is null || _shownSnapshot != snapshotId)
            {
                return;
            }

            Rows.Clear();
            foreach (var card in report.Overview.Sections.Concat(report.Overview.Account))
            {
                Rows.Add(new ReportRow(card.Title, card.Value.Text, card.Definition, card.Value.Detail ?? string.Empty, Rows.Count % 2 == 1));
            }

            foreach (var finding in report.Findings)
            {
                Rows.Add(new ReportRow(finding.Title, Value(finding), finding.Definition, string.Join("\n", finding.Samples), Rows.Count % 2 == 1));
            }

            Status = report.Overview.Freshness;
        }
        catch (Exception exception)
        {
            _shownSnapshot = null;
            Status = $"Unexpected error ({exception.GetType().Name}).";
        }
    }

    private static string Value(QualityFinding finding) => finding.Denominator is { } total
        ? $"{DisplayFormatter.Count(finding.Count)} ({DisplayFormatter.Percent(finding.Count, total)})"
        : DisplayFormatter.Count(finding.Count);
}
