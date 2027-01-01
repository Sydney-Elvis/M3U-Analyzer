using System.Collections.ObjectModel;
using System.Globalization;
using M3UAnalyzer.Analysis.Matching;
using M3UAnalyzer.Application.Comparing;
using M3UAnalyzer.Data.Sources;
using M3UAnalyzer.Domain.Catalog;
using M3UAnalyzer.Domain.Sources;

namespace M3UAnalyzer.Application.ViewModels;

public sealed record SummaryRow(string Label, string Same, string OtherQuality, string Unsure, string OnlyA, string OnlyB, bool Shaded);

public sealed record FactRow(string Label, string A, string B, bool Shaded);

public sealed record MatchRow(string Kind, string Result, string NameA, string NameB, string QualityA, string QualityB, string Reason, bool Shaded, MatchResult Match);

/// <summary>Two sources side by side: totals, then every match with its reason.</summary>
public sealed class CompareViewModel : ObservableObject
{
    public const int PageSize = 200;

    private const string AllKinds = "Everything";
    private const string AllResults = "All results";

    private readonly SourceRepository _sources;
    private readonly ComparisonService _service;
    private readonly TimeProvider _time;
    private Comparison? _comparison;
    private SourceSummary? _sourceA;
    private SourceSummary? _sourceB;
    private List<MatchResult> _filtered = [];
    private MatchRow? _selected;
    private string _kind = AllKinds;
    private string _result = AllResults;
    private string _searchText = string.Empty;
    private string _status = "Choose two sources, then Compare.";
    private int _page = 1;
    private bool _isBusy;

    public CompareViewModel(SourceRepository sources, ComparisonService service, AppPaths paths, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(paths);
        _sources = sources;
        _service = service;
        _time = time;
        ExportFolder = Path.Combine(paths.DataDirectory, "exports");
        CompareCommand = new AsyncCommand(_ => CompareAsync(), _ => !IsBusy, Report);
        ConfirmCommand = new AsyncCommand(_ => DecideAsync(true), _ => CanDecide, Report);
        RejectCommand = new AsyncCommand(_ => DecideAsync(false), _ => CanDecide, Report);
        ForgetCommand = new AsyncCommand(_ => DecideAsync(null), _ => !IsBusy && _selected?.Match.Confirmed == true, Report);
        ClearAnswersCommand = new AsyncCommand(_ => ClearAsync(), _ => !IsBusy && _comparison is not null, Report);
        ExportCommand = new AsyncCommand(_ => ExportAsync(), _ => !IsBusy && _comparison is not null, Report);
        NextPageCommand = new AsyncCommand(_ => GoAsync(_page + 1), _ => _page * PageSize < _filtered.Count, Report);
        PreviousPageCommand = new AsyncCommand(_ => GoAsync(_page - 1), _ => _page > 1, Report);
    }

    /// <summary>Where Export writes. The window points this somewhere easy to find.</summary>
    public string ExportFolder { get; set; }

    public ObservableCollection<SourceSummary> Sources { get; } = [];

    public ObservableCollection<SummaryRow> Summary { get; } = [];

    public ObservableCollection<FactRow> Facts { get; } = [];

    public ObservableCollection<MatchRow> Matches { get; } = [];

    public IReadOnlyList<string> Kinds { get; } = [AllKinds, "Channels", "Local channels", "Movies", "Series"];

    public IReadOnlyList<string> Results { get; } = [AllResults, "Same", "Same, other quality", "Unsure", "Only in first", "Only in second"];

    public AsyncCommand CompareCommand { get; }

    public AsyncCommand ConfirmCommand { get; }

    public AsyncCommand RejectCommand { get; }

    public AsyncCommand ForgetCommand { get; }

    public AsyncCommand ClearAnswersCommand { get; }

    public AsyncCommand ExportCommand { get; }

    public AsyncCommand NextPageCommand { get; }

    public AsyncCommand PreviousPageCommand { get; }

    public string Status { get => _status; private set => Set(ref _status, value); }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (Set(ref _isBusy, value))
            {
                RefreshCommands();
            }
        }
    }

    public SourceSummary? SourceA
    {
        get => _sourceA;
        set
        {
            if (value is not null)
            {
                Set(ref _sourceA, value);
            }
        }
    }

    public SourceSummary? SourceB
    {
        get => _sourceB;
        set
        {
            if (value is not null)
            {
                Set(ref _sourceB, value);
            }
        }
    }

    public string NameA => _comparison?.A.Source.Name ?? "First source";

    public string NameB => _comparison?.B.Source.Name ?? "Second source";

    public string OnlyAHeading => $"Only in {NameA}";

    public string OnlyBHeading => $"Only in {NameB}";

    public string Kind
    {
        get => _kind;
        set
        {
            if (value is not null && Set(ref _kind, value))
            {
                Filter();
            }
        }
    }

    public string Result
    {
        get => _result;
        set
        {
            if (value is not null && Set(ref _result, value))
            {
                Filter();
            }
        }
    }

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (Set(ref _searchText, value ?? string.Empty))
            {
                Filter();
            }
        }
    }

    public MatchRow? Selected
    {
        get => _selected;
        set
        {
            if (Set(ref _selected, value))
            {
                Raise(nameof(SelectedReason));
                RefreshCommands();
            }
        }
    }

    public string SelectedReason => _selected is null
        ? "Choose a row to see why, and to say whether it is right."
        : $"{_selected.Reason}{Group(NameA, _selected.Match.A)}{Group(NameB, _selected.Match.B)}";

    public string PageText => _filtered.Count == 0
        ? "No rows"
        : $"{(((_page - 1) * PageSize) + 1):N0}–{Math.Min(_page * PageSize, _filtered.Count):N0} of {_filtered.Count:N0}";

    private static string Group(string source, Work? work) => string.IsNullOrWhiteSpace(work?.Group) ? string.Empty : $"  ·  {source} group: {work.Group}";

    private bool CanDecide => !IsBusy && _selected?.Match is { A: not null, B: not null };

    /// <summary>Reloads the source list. A comparison whose sources changed is cleared.</summary>
    public async Task RefreshAsync()
    {
        try
        {
            var all = await Task.Run(() => _sources.ListAsync(CancellationToken.None));
            var withCatalog = all.Where(static source => source.CurrentSnapshotId is not null).ToList();
            var first = withCatalog.FirstOrDefault(source => source.Id == _sourceA?.Id) ?? withCatalog.FirstOrDefault();
            var second = withCatalog.FirstOrDefault(source => source.Id == _sourceB?.Id && source.Id != first?.Id)
                ?? withCatalog.FirstOrDefault(source => source.Id != first?.Id);
            Sources.Clear();
            foreach (var source in withCatalog)
            {
                Sources.Add(source);
            }

            _sourceA = first;
            _sourceB = second;
            Raise(nameof(SourceA));
            Raise(nameof(SourceB));

            if (_comparison is { } shown && !(Current(shown.A.Source, withCatalog) && Current(shown.B.Source, withCatalog)))
            {
                Show(null);
                Status = "A catalog changed. Compare again.";
            }
            else if (withCatalog.Count < 2)
            {
                Status = "Import two sources first.";
            }
        }
        catch (Exception exception)
        {
            Report($"Unexpected error ({exception.GetType().Name}).");
        }
    }

    private static bool Current(SourceSummary compared, List<SourceSummary> now) =>
        now.Any(source => source.Id == compared.Id && source.CurrentSnapshotId == compared.CurrentSnapshotId);

    private async Task CompareAsync()
    {
        if (_sourceA is not { } a || _sourceB is not { } b || a.Id == b.Id)
        {
            Status = "Choose two different sources.";
            return;
        }

        IsBusy = true;
        try
        {
            var progress = new Progress<string>(step =>
            {
                if (IsBusy)
                {
                    Status = step + "…";
                }
            });
            Status = "Comparing…";
            var comparison = await Task.Run(() => _service.CompareAsync(a, b, progress, CancellationToken.None));
            IsBusy = false;
            Show(comparison);
            Status = $"Left out: {comparison.A.Works.Events:N0} event slots and {comparison.A.Works.Headings:N0} headings in {a.Name}, "
                + $"{comparison.B.Works.Events:N0} and {comparison.B.Works.Headings:N0} in {b.Name}. Copies of one title are counted once."
                + NotCompared(comparison);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task DecideAsync(bool? confirmed)
    {
        if (_comparison is not { } comparison || _selected?.Match is not { A: { } a, B: { } b })
        {
            return;
        }

        IsBusy = true;
        try
        {
            var updated = await Task.Run(() => _service.DecideAsync(comparison, a.Key, b.Key, confirmed, CancellationToken.None));
            var page = _page;
            Show(updated);
            await GoAsync(Math.Min(page, Math.Max(1, ((_filtered.Count - 1) / PageSize) + 1)));
            Status = confirmed switch { true => "Marked as the same.", false => "Marked as different.", _ => "Answer forgotten." };
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task ClearAsync()
    {
        if (_comparison is not { } comparison)
        {
            return;
        }

        IsBusy = true;
        try
        {
            Show(await Task.Run(() => _service.ClearDecisionsAsync(comparison, CancellationToken.None)));
            Status = "All your answers about these two sources are forgotten.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task ExportAsync()
    {
        if (_comparison is not { } comparison)
        {
            return;
        }

        var file = await Task.Run(() => ComparisonExporter.WriteAsync(comparison, ExportFolder, _time.GetUtcNow().UtcDateTime, CancellationToken.None));
        Status = $"Exported to {file}";
    }

    private void Show(Comparison? comparison)
    {
        _comparison = comparison;
        Raise(nameof(NameA));
        Raise(nameof(NameB));
        Raise(nameof(OnlyAHeading));
        Raise(nameof(OnlyBHeading));
        Summary.Clear();
        Facts.Clear();
        if (comparison is not null)
        {
            BuildSummary(comparison);
            BuildFacts(comparison);
        }

        Filter();
    }

    private void BuildSummary(Comparison comparison)
    {
        foreach (var (kind, label) in new[] { (WorkKind.Channel, "Channels"), (WorkKind.LocalChannel, "Local channels"), (WorkKind.Movie, "Movies"), (WorkKind.Series, "Series") })
        {
            if (!comparison.Knows(kind))
            {
                Summary.Add(new SummaryRow(label, "Unknown", "Unknown", "Unknown", "Unknown", "Unknown", Summary.Count % 2 == 1));
                continue;
            }

            var counts = comparison.Matches.Where(match => match.Kind == kind).GroupBy(static match => match.Level).ToDictionary(static g => g.Key, static g => g.Count());
            string Count(MatchLevel level) => counts.GetValueOrDefault(level).ToString("N0", CultureInfo.CurrentCulture);
            Summary.Add(new SummaryRow(label, Count(MatchLevel.Same), Count(MatchLevel.SameOtherQuality), Count(MatchLevel.Unsure), Count(MatchLevel.OnlyA), Count(MatchLevel.OnlyB), Summary.Count % 2 == 1));
        }
    }

    /// <summary>Says which sections were left out, and which source lacks them.</summary>
    private static string NotCompared(Comparison comparison)
    {
        var text = string.Empty;
        foreach (var (kind, label) in new[] { (WorkKind.Channel, "Channels"), (WorkKind.Movie, "Movies"), (WorkKind.Series, "Series") })
        {
            var missing = new[] { comparison.A, comparison.B }.Where(side => !side.Knows(kind)).Select(static side => side.Source.Name).ToList();
            if (missing.Count > 0)
            {
                text += $" {label} not compared: not imported from {string.Join(" or ", missing)}.";
            }
        }

        return text;
    }

    private void BuildFacts(Comparison comparison)
    {
        void Fact(string label, string a, string b) => Facts.Add(new FactRow(label, a, b, Facts.Count % 2 == 1));
        var a = comparison.A;
        var b = comparison.B;
        Fact("Channels advertised 4K / Full HD / HD / SD", Channels(a), Channels(b));
        Fact("Movies advertised as 4K", Movies(a), Movies(b));

        static string Channels(ComparisonSide side) => !side.Knows(WorkKind.Channel) ? "Unknown" : string.Join(" / ", new[] { VideoQuality.UHD, VideoQuality.FHD, VideoQuality.HD, VideoQuality.SD }
            .Select(quality => side.Works.Works
                .Count(work => work.Kind is WorkKind.Channel or WorkKind.LocalChannel && work.Quality == quality)
                .ToString("N0", CultureInfo.CurrentCulture)));
        static string Movies(ComparisonSide side) => !side.Knows(WorkKind.Movie) ? "Unknown" : side.Works.Works
            .Count(static work => work.Kind == WorkKind.Movie && work.Quality == VideoQuality.UHD).ToString("N0", CultureInfo.CurrentCulture);
    }

    private void Filter()
    {
        IEnumerable<MatchResult> matches = _comparison?.Matches ?? [];
        matches = Kind switch
        {
            "Channels" => matches.Where(static m => m.Kind == WorkKind.Channel),
            "Local channels" => matches.Where(static m => m.Kind == WorkKind.LocalChannel),
            "Movies" => matches.Where(static m => m.Kind == WorkKind.Movie),
            "Series" => matches.Where(static m => m.Kind == WorkKind.Series),
            _ => matches,
        };
        var index = Results.ToList().IndexOf(Result);
        if (index > 0)
        {
            var level = (MatchLevel)(index - 1);
            matches = matches.Where(m => m.Level == level);
        }

        var words = SearchText.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length > 0)
        {
            matches = matches.Where(m => words.All(word => Contains(m.A, word) || Contains(m.B, word)));
        }

        _filtered = matches.ToList();
        _ = GoAsync(1);

        static bool Contains(Work? work, string word) => work?.Name.Contains(word, StringComparison.OrdinalIgnoreCase) == true;
    }

    private Task GoAsync(int page)
    {
        _page = Math.Max(1, page);
        Selected = null;
        Matches.Clear();
        foreach (var match in _filtered.Skip((_page - 1) * PageSize).Take(PageSize))
        {
            Matches.Add(new MatchRow(
                ComparisonText.Kind(match.Kind),
                ComparisonText.Level(match.Level, NameA, NameB) + (match.Confirmed ? " (yours)" : string.Empty),
                match.A?.Name ?? string.Empty,
                match.B?.Name ?? string.Empty,
                Stated(match.A),
                Stated(match.B),
                match.Reason,
                Matches.Count % 2 == 1,
                match));
        }

        Raise(nameof(PageText));
        RefreshCommands();
        return Task.CompletedTask;
    }

    /// <summary>On screen a quality nobody stated stays blank, as it does when browsing.</summary>
    private static string Stated(Work? work) => work is null || work.Quality == VideoQuality.Unknown ? string.Empty : work.Quality.ToString();

    private void RefreshCommands()
    {
        foreach (var command in new[] { CompareCommand, ConfirmCommand, RejectCommand, ForgetCommand, ClearAnswersCommand, ExportCommand, NextPageCommand, PreviousPageCommand })
        {
            command.Refresh();
        }
    }

    private void Report(string message) => Status = message;
}
