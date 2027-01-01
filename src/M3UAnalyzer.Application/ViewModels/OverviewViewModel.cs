using System.Collections.ObjectModel;
using M3UAnalyzer.Analysis.Counts;
using M3UAnalyzer.Analysis.Interests;
using M3UAnalyzer.Analysis.Presentation;
using M3UAnalyzer.Analysis.Quality;
using M3UAnalyzer.Application.Catalog;
using M3UAnalyzer.Application.Counts;
using M3UAnalyzer.Application.Interests;
using M3UAnalyzer.Data.Catalog;
using M3UAnalyzer.Data.Sources;
using M3UAnalyzer.Domain.Catalog;
using M3UAnalyzer.Domain.Imports;
using M3UAnalyzer.Domain.Sources;

namespace M3UAnalyzer.Application.ViewModels;

/// <summary>Every source's own numbers, up to four sources side by side. It marks no winner: more is not better.</summary>
public sealed class OverviewViewModel : ObservableObject, IDisposable
{
    public const int MaxColumns = 4;

    private const string Hint = "Choose a row to see what it means.";

    private static readonly HashSet<string> AboutLive = new(StringComparer.Ordinal) { "Q006", "Q007", "Q008", "Q011" };

    private static readonly Dictionary<string, ContentType> SectionTypes = new(StringComparer.Ordinal)
    {
        ["section-live"] = ContentType.Live,
        ["section-vod"] = ContentType.Vod,
        ["section-series"] = ContentType.Series,
        ["section-unknown"] = ContentType.Unknown,
    };

    private const string ForYou = "For you";

    /// <summary>The rows under "For you", shown only when something is picked.</summary>
    private static readonly (string Key, string Title, string Description, ContentType Type, CatalogSection Section, Interest Interest)[] InterestRows =
    [
        ("interest-live", "Channels for you", "Different regular channels from a country or region you picked, or in a language you picked. Event slots, 24/7 loops, replays and adult channels are left out, here and in the next two rows.", ContentType.Live, CatalogSection.Live, Interest.Mine),
        ("interest-live-other", "Other channels", "Different regular channels that are none of your picks.", ContentType.Live, CatalogSection.Live, Interest.Other),
        ("interest-live-unknown", "Not known if for you", "Different regular channels that could be one of your picks, but the provider does not say enough.", ContentType.Live, CatalogSection.Live, Interest.Unknown),
        ("interest-vod", "Movies labelled for you", "Different regular movies in groups the provider labelled with one of your picks. Most providers label few or none, so there can be more.", ContentType.Vod, CatalogSection.Vod, Interest.Mine),
        ("interest-series", "Series labelled for you", "Different regular series in groups the provider labelled with one of your picks. Most providers label few or none, so there can be more.", ContentType.Series, CatalogSection.Series, Interest.Mine),
    ];

    private readonly InterestStore _interests;
    private readonly SourceRepository _sources;
    private readonly ReportService _service;
    private readonly GuideQueries _guides;
    private readonly CountService _counts;
    private readonly SemaphoreSlim _oneAtATime = new(1, 1);
    private readonly Dictionary<string, CatalogReport> _reports = new(StringComparer.Ordinal);
    private Dictionary<string, string> _keys = new(StringComparer.Ordinal);
    private OverviewRow? _selected;
    private bool _isEmpty;
    private string _status = string.Empty;
    private string? _openedKey;
    private int _run;

    public OverviewViewModel(SourceRepository sources, ReportService service, GuideQueries guides, CountService counts, InterestStore interests, InterestsViewModel picks)
    {
        ArgumentNullException.ThrowIfNull(interests);
        _interests = interests;
        Interests = picks;
        interests.Changed += OnInterestsChanged;
        _sources = sources;
        _service = service;
        _guides = guides;
        _counts = counts;
        OpenCommand = new AsyncCommand(column => column is OverviewColumn chosen ? OpenAsync(chosen) : Task.CompletedTask, null, message => Status = message);
        Columns = Enumerable.Range(0, MaxColumns).Select(_ => new OverviewColumn(this)).ToList();
    }

    /// <summary>Every source that has a catalog.</summary>
    public ObservableCollection<SourceSummary> Sources { get; } = [];

    /// <summary>Always four. Those without a source are not used.</summary>
    public IReadOnlyList<OverviewColumn> Columns { get; }

    public ObservableCollection<OverviewRow> Rows { get; } = [];

    /// <summary>Explains a number in place of the table.</summary>
    public DrillViewModel Drill { get; } = new();

    /// <summary>Chooses countries, regions and languages in place of the table.</summary>
    public InterestsViewModel Interests { get; }

    /// <summary>Opens the chosen row's number of the column given.</summary>
    public AsyncCommand OpenCommand { get; }

    /// <summary>True when nothing was imported yet.</summary>
    public bool IsEmpty { get => _isEmpty; private set => Set(ref _isEmpty, value); }

    /// <summary>Only set when something went wrong.</summary>
    public string Status
    {
        get => _status;
        private set
        {
            if (Set(ref _status, value))
            {
                Raise(nameof(HasStatus));
            }
        }
    }

    public bool HasStatus => _status.Length > 0;

    public OverviewRow? Selected
    {
        get => _selected;
        set
        {
            if (Set(ref _selected, value))
            {
                Raise(nameof(SelectedText));
                RefreshOpen();
            }
        }
    }

    /// <summary>What hovering shows, for whoever cannot or does not want to hover.</summary>
    public string SelectedText
    {
        get
        {
            if (_selected is not { IsHeading: false } row)
            {
                return Hint;
            }

            var details = Columns.Zip(row.Cells)
                .Where(static pair => pair.First.Source is not null && pair.Second.Detail is not null)
                .Select(static pair => $"\n{pair.First.Source?.Name}: {pair.Second.Detail?.Replace("\n", "  ·  ", StringComparison.Ordinal)}");
            return $"{row.Title}: {row.Description}{string.Concat(details)}";
        }
    }

    /// <summary>Reloads the source list, then fills the columns that are new, changed or failed.</summary>
    public async Task RefreshAsync()
    {
        try
        {
            var (all, guides) = await Task.Run(async () => (await _sources.ListAsync(CancellationToken.None), await _guides.GetOverviewsAsync(CancellationToken.None)));
            var withCatalog = all.Where(static source => source.CurrentSnapshotId is not null).ToList();
            if (!Sources.SequenceEqual(withCatalog))
            {
                Sources.Clear();
                foreach (var source in withCatalog)
                {
                    Sources.Add(source);
                }
            }

            var kept = Columns.Select(column => withCatalog.FirstOrDefault(source => source.Id == column.Source?.Id)).OfType<SourceSummary>().ToList();
            var chosen = kept.Concat(withCatalog.Where(source => kept.All(k => k.Id != source.Id))).Take(MaxColumns).ToList();
            // The guide can be fetched again without a new catalog, so the catalog alone does not say whether a report is still right.
            _keys = withCatalog.ToDictionary(
                static source => source.Id,
                source => $"{source.CurrentSnapshotId}|{guides.GetValueOrDefault(source.Id)?.Status}|{guides.GetValueOrDefault(source.Id)?.ReadUtc?.Ticks}",
                StringComparer.Ordinal);
            foreach (var old in _reports.Keys.Except(_keys.Values).ToList())
            {
                _reports.Remove(old);
            }

            if (_openedKey is { } opened && !_keys.ContainsValue(opened))
            {
                await CloseAsync();
            }

            IsEmpty = withCatalog.Count == 0;
            Status = _interests.Problem ?? string.Empty;
            await ShowAsync(chosen);
        }
        catch (Exception exception)
        {
            Status = $"Unexpected error ({exception.GetType().Name}).";
        }
    }

    /// <summary>Puts a source in a column. If another column shows it already, the two change places.</summary>
    public Task ChooseAsync(OverviewColumn column, SourceSummary source)
    {
        var chosen = Columns.Select(static c => c.Source).ToList();
        var index = Columns.ToList().IndexOf(column);
        var other = chosen.FindIndex(shown => shown?.Id == source.Id);
        if (other >= 0)
        {
            chosen[other] = chosen[index];
        }

        chosen[index] = source;
        return ShowAsync(chosen.OfType<SourceSummary>().ToList());
    }

    internal bool CanOpen(OverviewColumn column) => _selected is { IsHeading: false } row && column.Report is { } report && Opener(report, row.Key) is not null;

    private async Task OpenAsync(OverviewColumn column)
    {
        if (_selected is not { } row || column is not { Report: { } report, Source: { CurrentSnapshotId: { } snapshotId } source } || Opener(report, row.Key) is not { } open)
        {
            return;
        }

        var (catalog, node) = await Task.Run(async () => (await _counts.GetCatalogAsync(snapshotId, CancellationToken.None), await open(snapshotId)));
        _openedKey = _keys.GetValueOrDefault(source.Id);
        await Drill.OpenAsync(source.Name, catalog, node);
    }

    private Task CloseAsync()
    {
        _openedKey = null;
        return Drill.CloseAsync();
    }

    /// <summary>How to open a number. Null when it is no count, is unknown, or is zero.</summary>
    private Func<string, Task<CountNode>>? Opener(CatalogReport report, string key)
    {
        if (InterestRows.FirstOrDefault(row => row.Key == key) is { Key: not null } mine)
        {
            var picks = _interests.Current;
            return !report.Imported.Contains(mine.Section) || report.Interests.Count(mine.Type, picks, mine.Interest) == 0 ? null : async snapshotId =>
            {
                var catalog = await _counts.GetCatalogAsync(snapshotId, CancellationToken.None);
                return CountTree.Leaf(mine.Title, mine.Description, InterestTally.Positions(catalog, mine.Type, picks, mine.Interest), true);
            };
        }

        if (SectionTypes.TryGetValue(key, out var type))
        {
            var card = key == report.Overview.UnknownType.Key ? report.Overview.UnknownType : report.Overview.Sections.First(section => section.Key == key);
            return card.Value.Kind != MetricKind.Value ? null : async snapshotId => CountTree.Section(await _counts.GetCatalogAsync(snapshotId, CancellationToken.None), type);
        }

        if (report.Guide.FirstOrDefault(card => card.Key == key) is { } guide)
        {
            return guide.ItemIds.Count == 0 ? null : async snapshotId =>
                CountTree.Leaf(guide.Title, guide.Definition, (await _counts.GetCatalogAsync(snapshotId, CancellationToken.None)).PositionsOf(guide.ItemIds), false);
        }

        return report.Findings.FirstOrDefault(finding => finding.RuleId == key) is { Count: > 0 } found && Known(found, report.Imported)
            ? snapshotId => _counts.OpenAsync(snapshotId, found, CancellationToken.None)
            : null;
    }

    private void RefreshOpen()
    {
        foreach (var column in Columns)
        {
            column.RefreshOpen();
        }
    }

    private async Task ShowAsync(List<SourceSummary> chosen)
    {
        var run = ++_run;
        for (var i = 0; i < MaxColumns; i++)
        {
            var source = i < chosen.Count ? chosen[i] : null;
            Columns[i].Show(source, source is null ? null : _reports.GetValueOrDefault(_keys[source.Id]), Sources.Count > MaxColumns);
        }

        Fill();

        // One after another: each may have to index a large catalog first.
        foreach (var column in Columns)
        {
            await LoadAsync(column, run);
            if (run != _run)
            {
                return;
            }
        }
    }

    private async Task LoadAsync(OverviewColumn column, int run)
    {
        if (column.Report is not null || column.Source is not { CurrentSnapshotId: { } snapshotId } source)
        {
            return;
        }

        var key = _keys[source.Id];

        await _oneAtATime.WaitAsync();
        try
        {
            if (run != _run)
            {
                return;
            }

            if (!_reports.TryGetValue(key, out var report))
            {
                var progress = new Progress<string>(step =>
                {
                    if (run == _run)
                    {
                        column.Step = step + "…";
                    }
                });
                report = await Task.Run(() => _service.BuildAsync(snapshotId, progress, CancellationToken.None));
                if (report is not null)
                {
                    _reports[key] = report;
                }
            }

            if (run == _run)
            {
                column.Finish(report, "Not found. Import it again.");
                Fill();
            }
        }
        catch (Exception exception)
        {
            // One source that fails must not hide the others. Only the type: the text can hold addresses.
            if (run == _run)
            {
                column.Finish(null, $"Unexpected error ({exception.GetType().Name}).");
                Fill();
            }
        }
        finally
        {
            _oneAtATime.Release();
        }
    }

    /// <summary>Writes every cell again. Rows stay the same objects, so scrolling and the chosen row are kept.</summary>
    private void Fill()
    {
        if (Columns.All(static column => column.Source is null))
        {
            Selected = null;
            Rows.Clear();
        }
        else if (Rows.Count == 0 && Columns.Select(static column => column.Report).FirstOrDefault(static report => report is not null) is { } first)
        {
            foreach (var row in Layout(first))
            {
                Rows.Add(row);
            }
        }

        ShowInterestRows();
        Interests.Offer(_reports.Values.Select(static report => report.Interests).ToList());
        for (var i = 0; i < MaxColumns; i++)
        {
            var values = Columns[i].Report is { } report ? Values(report, _interests.Current) : null;
            foreach (var row in Rows.Where(static row => !row.IsHeading))
            {
                var value = values?.GetValueOrDefault(row.Key) ?? new CellValue(Columns[i].EmptyText, null);
                row.Cells[i].Set(value.Text, value.Detail);
            }
        }

        Raise(nameof(SelectedText));
        RefreshOpen();
    }

    /// <summary>Adds or removes the rows for the picks. The other rows stay as they are.</summary>
    private void ShowInterestRows()
    {
        var shown = Rows.Count > 0 && Rows[0].Key == ForYou;
        if (Rows.Count == 0 || shown != _interests.Current.IsEmpty)
        {
            return;
        }

        if (shown)
        {
            if (InterestRows.Any(row => row.Key == _selected?.Key) || _selected?.Key == ForYou)
            {
                Selected = null;
            }

            for (var i = 0; i <= InterestRows.Length; i++)
            {
                Rows.RemoveAt(0);
            }

            return;
        }

        Rows.Insert(0, OverviewRow.Heading(ForYou));
        for (var i = 0; i < InterestRows.Length; i++)
        {
            Rows.Insert(i + 1, new OverviewRow(InterestRows[i].Key, InterestRows[i].Title, InterestRows[i].Description, false, i % 2 == 1));
        }
    }

    private async void OnInterestsChanged(object? sender, EventArgs e)
    {
        try
        {
            // An opened number may be about the picks there were.
            await CloseAsync();
            Status = string.Empty;
            Fill();
        }
        catch (Exception exception)
        {
            Status = $"Unexpected error ({exception.GetType().Name}).";
        }
    }

    private static CellValue InterestValue(CatalogReport report, PickSet picks, ContentType type, CatalogSection section, Interest interest)
    {
        if (!report.Imported.Contains(section))
        {
            return new CellValue("Unknown", "Not imported from this source.");
        }

        var (count, total) = (report.Interests.Count(type, picks, interest), report.Interests.Total(type));
        return type != ContentType.Live && count == 0 && total > 0 ? new CellValue("None labelled", "No group of this source names one of your picks. That does not mean there are none.")
            : total == 0 || type != ContentType.Live ? new CellValue(DisplayFormatter.Count(count), null)
            : new CellValue($"{DisplayFormatter.Count(count)} ({DisplayFormatter.Percent(count, total)})", null);
    }

    private static IEnumerable<OverviewRow> Layout(CatalogReport report)
    {
        yield return OverviewRow.Heading("Contents");
        foreach (var row in report.Overview.Sections.Append(report.Overview.UnknownType).Select(static (card, i) => new OverviewRow(card.Key, card.Title, card.Definition, false, i % 2 == 1)))
        {
            yield return row;
        }

        yield return OverviewRow.Heading("Account");
        foreach (var row in report.Overview.Account.Select(static (card, i) => new OverviewRow(card.Key, card.Title, card.Definition, false, i % 2 == 1)))
        {
            yield return row;
        }

        yield return OverviewRow.Heading("Guide");
        foreach (var row in report.Guide.Select(static (card, i) => new OverviewRow(card.Key, card.Title, card.Definition, false, i % 2 == 1)))
        {
            yield return row;
        }

        yield return OverviewRow.Heading("Quality");
        foreach (var row in report.Findings.Select(static (finding, i) => new OverviewRow(finding.RuleId, finding.Title, finding.Definition, false, i % 2 == 1)))
        {
            yield return row;
        }
    }

    private static Dictionary<string, CellValue> Values(CatalogReport report, PickSet picks)
    {
        var values = report.Overview.Sections.Append(report.Overview.UnknownType).Concat(report.Overview.Account).Concat(report.Guide)
            .ToDictionary(static card => card.Key, static card => new CellValue(card.Value.Text, card.Value.Detail), StringComparer.Ordinal);
        foreach (var row in InterestRows)
        {
            values[row.Key] = InterestValue(report, picks, row.Type, row.Section, row.Interest);
        }

        foreach (var finding in report.Findings)
        {
            values[finding.RuleId] = Known(finding, report.Imported)
                ? new CellValue(Text(finding), finding.Samples.Count == 0 ? null : string.Join("\n", finding.Samples))
                : new CellValue("Unknown", "Not imported from this source.");
        }

        return values;
    }

    /// <summary>A count about live entries says nothing when live was not imported, and no count does when nothing was.</summary>
    private static bool Known(QualityFinding finding, IReadOnlySet<CatalogSection> imported) =>
        AboutLive.Contains(finding.RuleId)
            ? imported.Contains(CatalogSection.Live)
            : imported.Contains(CatalogSection.Live) || imported.Contains(CatalogSection.Vod) || imported.Contains(CatalogSection.Series);

    private static string Text(QualityFinding finding) => finding.Denominator is { } total
        ? $"{DisplayFormatter.Count(finding.Count)} ({DisplayFormatter.Percent(finding.Count, total)})"
        : DisplayFormatter.Count(finding.Count);

    public void Dispose()
    {
        _interests.Changed -= OnInterestsChanged;
        _oneAtATime.Dispose();
    }

    private sealed record CellValue(string Text, string? Detail);
}
