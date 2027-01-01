using System.Collections.ObjectModel;
using M3UAnalyzer.Analysis.Guides;
using M3UAnalyzer.Analysis.Interests;
using M3UAnalyzer.Analysis.Matching;
using M3UAnalyzer.Analysis.Presentation;
using M3UAnalyzer.Application.Comparing;
using M3UAnalyzer.Application.Exports;
using M3UAnalyzer.Application.Guides;
using M3UAnalyzer.Application.Interests;
using M3UAnalyzer.Data.Sources;
using M3UAnalyzer.Domain.Catalog;
using M3UAnalyzer.Domain.Sources;

namespace M3UAnalyzer.Application.ViewModels;

/// <summary>Two to four sources side by side: totals, then one row per title with the reasons behind it.</summary>
public sealed class CompareViewModel : ObservableObject, IDisposable
{
    public const int MaxColumns = TitleRows.MaxSources;
    public const int PageSize = 200;
    public const string TitlesView = "Titles";
    public const string GuidesView = "Guides";
    public const string HiddenView = "Hidden";
    public const string EverythingScope = "Everything";
    public const string MineScope = "For you";
    public const string OtherScope = "Other";
    public const string UnknownScope = "Unknown";

    private const string AllKinds = "Everything";
    private const string AllResults = "All results";
    private const string AllGuides = "Any guide";
    private const string AllChannels = "All channels";
    private const string NationalChannels = "National channels";
    private const string LocalChannels = "Local channels";
    private const string NoChoice = "Tick two to four sources, then Compare.";

    /// <summary>Guides read further apart than this are not measured fairly.</summary>
    private static readonly TimeSpan FarApart = TimeSpan.FromHours(6);

    private static readonly (WorkKind Kind, string Label)[] KindLabels =
        [(WorkKind.Channel, "Channels"), (WorkKind.LocalChannel, "Local channels"), (WorkKind.Movie, "Movies"), (WorkKind.Series, "Series")];

    private readonly SourceRepository _sources;
    private readonly ComparisonService _service;
    private readonly TimeProvider _time;
    private readonly InterestStore _interests;

    /// <summary>All of it: what answers and "Export all" are about.</summary>
    private Comparison? _comparison;

    /// <summary>The part of it in <see cref="Scope"/>: what the page shows.</summary>
    private Comparison? _shown;
    private string _scope;
    private bool _hadPicks;
    private List<ComparedRow> _filtered = [];
    private List<(string Name, Func<ComparedRow, bool> Keep)> _resultFilters = [(AllResults, static _ => true)];
    private List<(string Name, Func<ComparedRow, bool> Keep)> _guideFilters = [(AllGuides, static _ => true)];
    private IReadOnlyList<string> _results = [AllResults];
    private IReadOnlyList<string> _guideResults = [AllGuides];
    private Func<ComparedRow, bool>? _opened;
    private string _openedText = string.Empty;
    private CompareRow? _selected;
    private LinkRow? _selectedLink;
    private string _totalsView = TitlesView;
    private string _guideScope = AllChannels;
    private string _guideNotes = string.Empty;
    private string _kind = AllKinds;
    private string _result = AllResults;
    private string _guideResult = AllGuides;
    private string _searchText = string.Empty;
    private string _status = NoChoice;
    private int _page = 1;
    private bool _isBusy;
    private bool _replacingLists;

    public CompareViewModel(SourceRepository sources, ComparisonService service, InterestStore interests, AppPaths paths, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(interests);
        _interests = interests;
        _hadPicks = HasPicks;
        _scope = _hadPicks ? MineScope : EverythingScope;
        interests.Changed += OnInterestsChanged;
        _sources = sources;
        _service = service;
        _time = time;
        ExportFolder = Path.Combine(paths.DataDirectory, "exports");
        CompareCommand = new AsyncCommand(_ => CompareAsync(), _ => !IsBusy, Report);
        ConfirmCommand = new AsyncCommand(_ => DecideAsync(true), _ => !IsBusy && _selectedLink is { Answer: not true }, Report);
        RejectCommand = new AsyncCommand(_ => DecideAsync(false), _ => !IsBusy && _selectedLink is { Answer: not false }, Report);
        ForgetCommand = new AsyncCommand(_ => DecideAsync(null), _ => !IsBusy && _selectedLink is { Answer: not null }, Report);
        ClearAnswersCommand = new AsyncCommand(_ => ClearAsync(), _ => !IsBusy && AnswerCount > 0, Report);
        ExportCommand = new AsyncCommand(_ => ExportAsync(onlyList: false), _ => !IsBusy && _comparison is not null, Report);
        ExportListCommand = new AsyncCommand(_ => ExportAsync(onlyList: true), _ => !IsBusy && _filtered.Count > 0, Report);
        OpenTotalCommand = new AsyncCommand(cell => (cell as TotalCell)?.Open?.Invoke() ?? Task.CompletedTask, null, Report);
        ShowAllCommand = new AsyncCommand(_ => ShowAllAsync(), null, Report);
        NextPageCommand = new AsyncCommand(_ => GoAsync(_page + 1), _ => _page * PageSize < _filtered.Count, Report);
        PreviousPageCommand = new AsyncCommand(_ => GoAsync(_page - 1), _ => _page > 1, Report);
    }

    /// <summary>Raised when an export ends, well or not. The window shows it, because a line of text is easily missed.</summary>
    public event EventHandler<ExportNotice>? Exported;

    /// <summary>Where Export writes. The window points this somewhere easy to find.</summary>
    public string ExportFolder { get; set; }

    /// <summary>Every source with a catalog.</summary>
    public ObservableCollection<SourceChoice> Choices { get; } = [];

    /// <summary>Always four. Those without a source are not used.</summary>
    public IReadOnlyList<CompareColumn> Columns { get; } = Enumerable.Range(0, MaxColumns).Select(static _ => new CompareColumn()).ToList();

    public ObservableCollection<TotalRow> LeftTotals { get; } = [];

    public ObservableCollection<TotalRow> RightTotals { get; } = [];

    public ObservableCollection<CompareRow> Rows { get; } = [];

    /// <summary>What each source has for the chosen row.</summary>
    public ObservableCollection<DetailLine> Detail { get; } = [];

    /// <summary>The reasons of the chosen row. An answer is about the chosen one.</summary>
    public ObservableCollection<LinkRow> Links { get; } = [];

    /// <summary>Explains a number of the totals.</summary>
    public DrillViewModel Drill { get; } = new();

    public IReadOnlyList<string> TotalsViews { get; } = [TitlesView, GuidesView, HiddenView];

    public IReadOnlyList<string> Scopes { get; } = [EverythingScope, MineScope, OtherScope, UnknownScope];

    public IReadOnlyList<string> GuideScopes { get; } = [AllChannels, NationalChannels, LocalChannels];

    public IReadOnlyList<string> Kinds { get; } = [AllKinds, .. KindLabels.Select(static kind => kind.Label)];

    public IReadOnlyList<string> Results { get => _results; private set => Set(ref _results, value); }

    public IReadOnlyList<string> GuideResults { get => _guideResults; private set => Set(ref _guideResults, value); }

    public AsyncCommand CompareCommand { get; }

    public AsyncCommand ConfirmCommand { get; }

    public AsyncCommand RejectCommand { get; }

    public AsyncCommand ForgetCommand { get; }

    public AsyncCommand ClearAnswersCommand { get; }

    /// <summary>Exports every row.</summary>
    public AsyncCommand ExportCommand { get; }

    /// <summary>Exports the rows the filters leave, on all pages.</summary>
    public AsyncCommand ExportListCommand { get; }

    /// <summary>Takes the <see cref="TotalCell"/> that was pressed.</summary>
    public AsyncCommand OpenTotalCommand { get; }

    public AsyncCommand ShowAllCommand { get; }

    public AsyncCommand NextPageCommand { get; }

    public AsyncCommand PreviousPageCommand { get; }

    public string Status { get => _status; private set => Set(ref _status, value); }

    /// <summary>How many Same and Not the same were given about the sources on screen.</summary>
    public int AnswerCount => _comparison?.Decisions.Count ?? 0;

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

    public string TotalsView
    {
        get => _totalsView;
        set
        {
            if (value is not null && Set(ref _totalsView, value))
            {
                Raise(nameof(ShowsGuides));
                Raise(nameof(ShowsTotals));
                BuildTotals();
            }
        }
    }

    /// <summary>Hiding them leaves more room for the list.</summary>
    public bool ShowsTotals => _totalsView != HiddenView;

    public bool ShowsGuides => _totalsView == GuidesView;

    /// <summary>Without picks there is nothing to tell apart.</summary>
    public bool HasPicks => !_interests.Current.IsEmpty;

    /// <summary>Which titles the whole page is about, as far as the person's picks tell.</summary>
    public string Scope
    {
        get => _scope;
        set
        {
            if (value is not null && Set(ref _scope, value))
            {
                ShowScope();
            }
        }
    }

    public string ScopeNote => !HasPicks ? string.Empty : Scope switch
    {
        MineScope => "Most providers do not label movies and series, so only the labelled ones are here. 24/7 channels count too, unlike on Overview.",
        OtherScope => "Titles the providers label as something you did not pick.",
        UnknownScope => "The providers do not say enough about these. Most movies and series are here.",
        _ => string.Empty,
    };

    public string GuideScope
    {
        get => _guideScope;
        set
        {
            if (value is not null && Set(ref _guideScope, value))
            {
                BuildTotals();
            }
        }
    }

    /// <summary>When the guides are measured from, and whether they agree.</summary>
    public string GuideNotes { get => _guideNotes; private set => Set(ref _guideNotes, value); }

    public string Kind { get => _kind; set => SetFilter(ref _kind, value, nameof(Kind)); }

    public string Result { get => _result; set => SetFilter(ref _result, value, nameof(Result)); }

    public string GuideResult { get => _guideResult; set => SetFilter(ref _guideResult, value, nameof(GuideResult)); }

    public string SearchText { get => _searchText; set => SetFilter(ref _searchText, value ?? string.Empty, nameof(SearchText)); }

    /// <summary>The number whose rows the list shows, or empty.</summary>
    public string OpenedText
    {
        get => _openedText;
        private set
        {
            if (Set(ref _openedText, value))
            {
                Raise(nameof(HasOpened));
            }
        }
    }

    public bool HasOpened => _openedText.Length > 0;

    public CompareRow? Selected
    {
        get => _selected;
        set
        {
            if (Set(ref _selected, value))
            {
                Raise(nameof(HasSelected));
                ShowDetail();
            }
        }
    }

    public bool HasSelected => _selected is not null;

    public LinkRow? SelectedLink
    {
        get => _selectedLink;
        set
        {
            if (Set(ref _selectedLink, value))
            {
                RefreshCommands();
            }
        }
    }

    public string PageText => _filtered.Count == 0
        ? "No rows"
        : $"{(((_page - 1) * PageSize) + 1):N0}–{Math.Min(_page * PageSize, _filtered.Count):N0} of {_filtered.Count:N0}";

    /// <summary>Reloads the source list, keeping the ticks. A comparison whose sources changed is cleared.</summary>
    public async Task RefreshAsync()
    {
        try
        {
            var all = await Task.Run(() => _sources.ListAsync(CancellationToken.None));
            var withCatalog = all.Where(static source => source.CurrentSnapshotId is not null).ToList();
            var chosen = Choices.Where(static choice => choice.IsChosen).Select(static choice => choice.Source.Id).ToHashSet(StringComparer.Ordinal);
            var seen = Choices.Select(static choice => choice.Source.Id).ToHashSet(StringComparer.Ordinal);
            var room = MaxColumns - withCatalog.Count(source => chosen.Contains(source.Id));
            Choices.Clear();
            foreach (var source in withCatalog)
            {
                // New sources are ticked while there is room, as on the Overview page.
                var isNew = !seen.Contains(source.Id) && room > 0;
                room -= isNew ? 1 : 0;
                Choices.Add(new SourceChoice(source, isNew || chosen.Contains(source.Id), ChoiceChanged));
            }

            if (_comparison is { } shown && !shown.Sides.All(side => withCatalog.Any(source => source.Id == side.Source.Id && source.CurrentSnapshotId == side.Source.CurrentSnapshotId)))
            {
                await ShowAsync(null);
                Status = "A catalog changed. Compare again.";
            }
            else if (withCatalog.Count < 2)
            {
                Status = "Import two sources first.";
            }
            else if (_comparison is null)
            {
                Status = NoChoice;
            }
        }
        catch (Exception exception)
        {
            Report($"Unexpected error ({exception.GetType().Name}).");
        }
    }

    private void ChoiceChanged()
    {
        var count = Choices.Count(static choice => choice.IsChosen);
        Status = count is < TitleRows.MinSources or > TitleRows.MaxSources ? NoChoice : $"{count} sources ticked. Press Compare.";
    }

    private async Task CompareAsync()
    {
        var chosen = Choices.Where(static choice => choice.IsChosen).Select(static choice => choice.Source).ToList();
        if (chosen.Count is < TitleRows.MinSources or > TitleRows.MaxSources)
        {
            Status = NoChoice;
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
            var comparison = await Task.Run(() => _service.CompareAsync(chosen, progress, CancellationToken.None));
            IsBusy = false;
            await ShowAsync(comparison);
            Status = "Left out: " + string.Join("; ", comparison.Sides.Select(static side => $"{side.Works.Events:N0} event slots and {side.Works.Headings:N0} headings in {side.Source.Name}"))
                + ". Copies of one title are counted once." + NotCompared(comparison);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task DecideAsync(bool? confirmed)
    {
        if (_comparison is not { } comparison || _selectedLink is not { } link)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var updated = await Task.Run(() => _service.DecideAsync(comparison, link.First, link.FirstKey, link.Second, link.SecondKey, confirmed, CancellationToken.None));
            await ShowAsync(updated, keepPlace: true);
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
            await ShowAsync(await Task.Run(() => _service.ClearDecisionsAsync(comparison, CancellationToken.None)), keepPlace: true);
            Status = "All your answers about these sources are forgotten.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task ExportAsync(bool onlyList)
    {
        if (_comparison is not { } comparison)
        {
            return;
        }

        var rows = onlyList ? _filtered : comparison.Rows;
        var name = $"comparison-{(onlyList ? "list-" : string.Empty)}{CsvFile.Stamp(_time.GetLocalNow())}.csv";
        ExportNotice notice;
        IsBusy = true;
        Status = "Exporting…";
        try
        {
            var file = await Task.Run(() => ComparisonExporter.WriteAsync(comparison, rows, ExportFolder, name, CancellationToken.None));
            notice = ExportNotice.Done($"{rows.Count:N0} {(rows.Count == 1 ? "title" : "titles")} exported.", file);
            Status = $"Exported to {file}";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            notice = ExportNotice.Failed(ExportFolder);
            Status = "The export failed.";
        }
        finally
        {
            IsBusy = false;
        }

        Exported?.Invoke(this, notice);
    }

    private async Task ShowAsync(Comparison? comparison, bool keepPlace = false)
    {
        var page = _page;
        _comparison = comparison;
        for (var i = 0; i < MaxColumns; i++)
        {
            Columns[i].Name = comparison?.Sides.ElementAtOrDefault(i)?.Source.Name ?? string.Empty;
        }

        _shown = InScope(comparison);
        await Drill.CloseAsync();
        if (!keepPlace)
        {
            // An opened number belongs to the comparison it was counted in.
            _opened = null;
            OpenedText = string.Empty;
            BuildFilters();
        }

        BuildTotals();
        Filter();
        Raise(nameof(AnswerCount));
        if (keepPlace)
        {
            await GoAsync(Math.Min(page, Math.Max(1, ((_filtered.Count - 1) / PageSize) + 1)));
        }
    }

    private Comparison? InScope(Comparison? comparison) => !HasPicks ? comparison : Scope switch
    {
        MineScope => comparison?.Only(_interests.Current, Interest.Mine),
        OtherScope => comparison?.Only(_interests.Current, Interest.Other),
        UnknownScope => comparison?.Only(_interests.Current, Interest.Unknown),
        _ => comparison,
    };

    private void ShowScope()
    {
        Raise(nameof(ScopeNote));
        _shown = InScope(_comparison);

        // An opened number was counted among other titles.
        _opened = null;
        OpenedText = string.Empty;
        _ = Drill.CloseAsync();
        BuildTotals();
        Filter();
    }

    private void OnInterestsChanged(object? sender, EventArgs e)
    {
        var hasPicks = HasPicks;
        if (hasPicks != _hadPicks)
        {
            _hadPicks = hasPicks;
            _scope = hasPicks ? MineScope : EverythingScope;
            Raise(nameof(HasPicks));
            Raise(nameof(Scope));
        }

        ShowScope();
    }

    public void Dispose() => _interests.Changed -= OnInterestsChanged;

    /// <summary>The filters name the sources, so they are made again for every comparison.</summary>
    private void BuildFilters()
    {
        var names = _comparison?.Sides.Select(static side => side.Source.Name).ToList() ?? [];
        _resultFilters = [(AllResults, static _ => true)];
        _guideFilters = [(AllGuides, static _ => true)];
        if (names.Count > 0)
        {
            _resultFilters.Add(("In all", row => !row.Row.Unsure && row.Present == names.Count));
            _resultFilters.AddRange(names.Select((name, side) => ($"Only in {name}", (Func<ComparedRow, bool>)(row => !row.Row.Unsure && row.Present == 1 && row.Row.Cells[side] is not null))));
            _resultFilters.AddRange(names.Select((name, side) => ($"Missing from {name}", (Func<ComparedRow, bool>)(row => _comparison?.IsMissing(row, side) == true))));
            _resultFilters.Add(("Quality differs", static row => !row.Row.Unsure && row.OtherQuality));
            _resultFilters.Add(("Unsure", static row => row.Row.Unsure));
        }

        if (_comparison?.GuidesFrom is not null)
        {
            _guideFilters.AddRange(names.Select((name, side) => ($"{name} better", (Func<ComparedRow, bool>)(row => row.Guide is { Verdict: GuideVerdict.Better } guide && guide.Best[0] == side))));
            _guideFilters.Add(("Equal guides", static row => row.Guide?.Verdict is GuideVerdict.Equal or GuideVerdict.Shared));
            _guideFilters.Add(("None has a guide", static row => row.Guide?.Verdict == GuideVerdict.Neither));
            _guideFilters.Add(("Cannot compare", static row => row.Guide?.Verdict == GuideVerdict.CannotCompare));
            _guideFilters.Add(("Listings shifted", static row => Has(row, GuideAgreementKind.Shifted)));
            _guideFilters.Add(("Listings differ", static row => Has(row, GuideAgreementKind.Different)));
        }

        // A picker whose list is replaced picks an entry itself and writes it back. That is not the person's choice.
        _replacingLists = true;
        Results = _resultFilters.Select(static filter => filter.Name).ToList();
        GuideResults = _guideFilters.Select(static filter => filter.Name).ToList();
        _replacingLists = false;
        _result = AllResults;
        _guideResult = AllGuides;
        Raise(nameof(Result));
        Raise(nameof(GuideResult));

        static bool Has(ComparedRow row, GuideAgreementKind kind) => row.Guide?.Agreements.Any(pair => pair.Agreement.Kind == kind) == true;
    }

    private void BuildTotals()
    {
        LeftTotals.Clear();
        RightTotals.Clear();
        GuideNotes = string.Empty;
        if (_shown is not { } comparison || !ShowsTotals)
        {
            return;
        }

        if (ShowsGuides)
        {
            BuildGuideTotals(comparison);
            return;
        }

        foreach (var (kind, label) in KindLabels)
        {
            var target = kind is WorkKind.Channel or WorkKind.LocalChannel ? LeftTotals : RightTotals;
            var totals = comparison.Sides.Select((_, side) => comparison.Totals(side, kind)).ToList();
            target.Add(Heading(label));
            Add("Has", "Different titles this source has. Copies of one title are counted once.", static totals => totals.Has, null);
            Add("Only here", "Titles nothing else on this page has. You would lose these by dropping the source.", static totals => totals.OnlyHere, 1);
            Add("Missing here", "Titles that another source on this page surely has and this one does not.", static totals => totals.Missing, -1);
            Add("Unsure", "Titles with something similar in another source. They count as neither shared, only here nor missing.", static totals => totals.Unsure, 2);
            if (kind != WorkKind.Series && kind != WorkKind.LocalChannel)
            {
                target.Add(Quality(comparison, kind, target.Count % 2 == 0));
            }

            void Add(string title, string description, Func<TitleTotals, int> value, int? part) =>
                target.Add(new TotalRow(title, description, Cells(side => totals[side] is not { } found
                    ? new TotalCell("Unknown", true, null)
                    : new TotalCell(part is null && found.Has == 0 && Scope == MineScope && target == RightTotals && HasAny(side, kind) ? "None labelled" : DisplayFormatter.Count(value(found)), true, value(found) == 0 ? null : part == -1
                        ? () => OpenRowsAsync($"{label} missing from {comparison.Sides[side].Source.Name}", row => row.Row.Kind == kind && comparison.IsMissing(row, side))
                        : () => OpenTitlesAsync(comparison, side, kind, part))), false, target.Count % 2 == 0));
        }
    }

    /// <summary>True when the source has such titles at all. Zero of them being mine then only says that it does not label them.</summary>
    private bool HasAny(int side, WorkKind kind) => _comparison?.Sides[side].Works.Works.Any(work => work.Kind == kind) == true;

    private static TotalRow Quality(Comparison comparison, WorkKind kind, bool shaded)
    {
        var movies = kind == WorkKind.Movie;
        return new TotalRow(
            movies ? "Advertised as 4K" : "4K / FHD / HD / SD",
            movies ? "Movies whose name says 4K. Names are not proof." : "Channels by the best quality their names state, local ones included. Names are not proof.",
            Cells(comparison.Sides.Count, side => new TotalCell(
                !comparison.Sides[side].Knows(kind) ? "Unknown" : string.Join(" / ", (movies ? new[] { VideoQuality.UHD } : [VideoQuality.UHD, VideoQuality.FHD, VideoQuality.HD, VideoQuality.SD])
                    .Select(quality => DisplayFormatter.Count(comparison.Works(side).Count(work => work.Quality == quality
                        && (movies ? work.Kind == WorkKind.Movie : work.Kind is WorkKind.Channel or WorkKind.LocalChannel))))),
                true,
                null)),
            false,
            shaded);
    }

    private void BuildGuideTotals(Comparison comparison)
    {
        if (comparison.GuidesFrom is not { } at)
        {
            GuideNotes = "No guide was read for these sources. Add a guide on the Sources page and choose Guide only.";
            return;
        }

        WorkKind? scope = _guideScope switch { NationalChannels => WorkKind.Channel, LocalChannels => WorkKind.LocalChannel, _ => null };
        bool InScope(ComparedRow row) => row.Guide is not null && (scope is null || row.Row.Kind == scope);
        static bool IsShared(ComparedRow row) => row.Guide?.Verdict is not (null or GuideVerdict.OnlyOneSource or GuideVerdict.UnsureMatch);

        var rows = comparison.Rows.Where(InScope).ToList();
        var shared = rows.Where(IsShared).ToList();
        LeftTotals.Add(Heading($"{DisplayFormatter.Count(shared.Count)} shared channels"));
        foreach (var rating in Enum.GetValues<GuideRating>())
        {
            Add(LeftTotals, GuideText.Rating(rating), "Shared channels whose best copy has this guide.", IsShared, (row, side) => row.Guide?.Cells[side]?.Rating?.Rating == rating, share: true);
        }

        Add(LeftTotals, "Approximate match only", "Several guide channels fit, so none is counted as a guide.", IsShared, static (row, side) => row.Guide?.Cells[side]?.IsApproximate == true, share: true);

        RightTotals.Add(Heading("Compared"));
        Add(RightTotals, "Better guide", "Full beats partial, and partial beats the rest. Of two partial guides, one must cover at least 2 more hours.", IsShared,
            static (row, side) => row.Guide is { Verdict: GuideVerdict.Better } guide && guide.Best[0] == side, share: false);
        Add(RightTotals, "Only here", "Channels no other source on this page has. They do not count for the numbers on the left.", static row => row.Guide?.Verdict == GuideVerdict.OnlyOneSource,
            static (row, side) => row.Row.Cells[side] is not null, share: false, needsGuide: false);
        Add(RightTotals, "Only here, full guide", "Channels no other source on this page has, with a full guide.", static row => row.Guide?.Verdict == GuideVerdict.OnlyOneSource,
            static (row, side) => row.Guide?.Cells[side]?.Rating?.Rating == GuideRating.Full, share: false);

        int Verdicts(GuideVerdict verdict) => rows.Count(row => row.Guide?.Verdict == verdict);
        var notes = new List<string>
        {
            $"The 24 hours from {at.ToLocalTime():yyyy-MM-dd HH:mm}, the latest download. Equal: {Verdicts(GuideVerdict.Equal):N0}"
                + (comparison.Sides.Count > 2 ? $", several share the best: {Verdicts(GuideVerdict.Shared):N0}" : string.Empty)
                + $", none has a guide: {Verdicts(GuideVerdict.Neither):N0}, cannot compare: {Verdicts(GuideVerdict.CannotCompare):N0}, unsure matches left out: {Verdicts(GuideVerdict.UnsureMatch):N0}.",
        };
        notes.AddRange(comparison.Sides.Where(static side => side.Guide is null).Select(static side => $"{side.Source.Name}: guide unknown, it was not read."));
        notes.AddRange(comparison.Sides.Where(side => side.Guide is { } guide && at - guide.ReadUtc > FarApart)
            .Select(side => $"{side.Source.Name}'s guide is {GuideText.Hours(at - (side.Guide?.ReadUtc ?? at))} older and looks worse for that alone. Read it again on the Sources page."));
        notes.AddRange(Agreements(comparison, rows));
        notes.Add("If two sources use the same outside guide, this only shows how well each playlist links to it.");
        GuideNotes = string.Join('\n', notes);

        void Add(ObservableCollection<TotalRow> target, string title, string description, Func<ComparedRow, bool> among, Func<ComparedRow, int, bool> counts, bool share, bool needsGuide = true) =>
            target.Add(new TotalRow(title, description, Cells(comparison.Sides.Count, side =>
            {
                if ((needsGuide && comparison.Sides[side].Guide is null) || !comparison.Sides[side].Knows(WorkKind.Channel))
                {
                    return new TotalCell("Unknown", true, null);
                }

                var count = rows.Count(row => among(row) && counts(row, side));
                var total = share ? shared.Count(row => row.Row.Cells[side] is not null) : 0;
                return new TotalCell(
                    share ? $"{DisplayFormatter.Count(count)} ({DisplayFormatter.Percent(count, total)})" : DisplayFormatter.Count(count),
                    true,
                    count == 0 ? null : () => OpenRowsAsync($"{comparison.Sides[side].Source.Name}: {title.ToLowerInvariant()}", row => InScope(row) && among(row) && counts(row, side)));
            }), false, target.Count % 2 == 0));
    }

    /// <summary>One line for every two sources: do they say the same is on?</summary>
    private static IEnumerable<string> Agreements(Comparison comparison, List<ComparedRow> rows)
    {
        foreach (var pair in rows.SelectMany(static row => row.Guide?.Agreements ?? []).GroupBy(static pair => (pair.First, pair.Second)).OrderBy(static pair => pair.Key))
        {
            var (first, second) = (comparison.Sides[pair.Key.First].Source.Name, comparison.Sides[pair.Key.Second].Source.Name);
            int Count(GuideAgreementKind kind) => pair.Count(item => item.Agreement.Kind == kind);
            var said = pair.Count() - Count(GuideAgreementKind.TooLittle);
            if (said == 0)
            {
                continue;
            }

            var usual = pair.Where(static item => item.Agreement.Kind == GuideAgreementKind.Shifted).GroupBy(static item => item.Agreement.Shift).OrderByDescending(static shift => shift.Count()).FirstOrDefault();
            yield return $"{first} and {second} list the same programmes on {Count(GuideAgreementKind.Agree):N0} of {said:N0} channels; partly the same on {Count(GuideAgreementKind.Partly):N0}, "
                + $"different on {Count(GuideAgreementKind.Different):N0}, shifted on {Count(GuideAgreementKind.Shifted):N0}"
                + (usual is null ? "." : $" ({usual.Count():N0} of them: {second} looks {GuideText.Hours(usual.Key.Duration())} {(usual.Key > TimeSpan.Zero ? "later" : "earlier")}).");
        }
    }

    private static TotalRow Heading(string title) => new(title, string.Empty, Cells(0, static _ => new TotalCell(string.Empty, false, null)), true, false);

    private IReadOnlyList<TotalCell> Cells(Func<int, TotalCell> make) => Cells(_comparison?.Sides.Count ?? 0, make);

    private static List<TotalCell> Cells(int used, Func<int, TotalCell> make) =>
        Enumerable.Range(0, MaxColumns).Select(side => side < used ? make(side) : new TotalCell(string.Empty, false, null)).ToList();

    /// <summary>Explains a number of one source, step by step.</summary>
    private async Task OpenTitlesAsync(Comparison comparison, int side, WorkKind kind, int? part)
    {
        var node = await Task.Run(() => comparison.Open(side, kind));
        await Drill.OpenAsync(comparison.Sides[side].Source.Name, comparison.Sides[side].Catalog, node, part is { } step ? node.Parts[step].Title : null);
    }

    /// <summary>Shows the rows behind a number in the list. The other filters are reset, so that the list has as many rows as the number says.</summary>
    private Task OpenRowsAsync(string title, Func<ComparedRow, bool> rows)
    {
        ResetFilters();
        _opened = rows;
        OpenedText = title;
        Filter();
        return Task.CompletedTask;
    }

    private Task ShowAllAsync()
    {
        ResetFilters();
        _opened = null;
        OpenedText = string.Empty;
        Filter();
        return Task.CompletedTask;
    }

    private void ResetFilters()
    {
        _kind = AllKinds;
        _result = AllResults;
        _guideResult = AllGuides;
        _searchText = string.Empty;
        Raise(nameof(Kind));
        Raise(nameof(Result));
        Raise(nameof(GuideResult));
        Raise(nameof(SearchText));
    }

    /// <summary>Says which sections were left out, and which sources lack them.</summary>
    private static string NotCompared(Comparison comparison)
    {
        var text = string.Empty;
        foreach (var (kind, label) in KindLabels.Where(static kind => kind.Kind != WorkKind.LocalChannel))
        {
            var missing = comparison.Sides.Where(side => !side.Knows(kind)).Select(static side => side.Source.Name).ToList();
            if (missing.Count > 0)
            {
                text += comparison.Knows(kind)
                    ? $" {label} compared without {string.Join(" and ", missing)}: not imported."
                    : $" {label} not compared: not imported from {string.Join(" or ", missing)}.";
            }
        }

        return text;
    }

    private void SetFilter(ref string field, string? value, string name)
    {
        if (value is not null && !_replacingLists && Set(ref field, value, name))
        {
            Filter();
        }
    }

    private void Filter()
    {
        IEnumerable<ComparedRow> rows = _shown?.Rows ?? [];
        if (_opened is { } opened)
        {
            rows = rows.Where(opened);
        }

        if (KindLabels.FirstOrDefault(kind => kind.Label == Kind) is { Label: not null } chosen)
        {
            rows = rows.Where(row => row.Row.Kind == chosen.Kind);
        }

        if (Result != AllResults && _resultFilters.FirstOrDefault(filter => filter.Name == Result).Keep is { } result)
        {
            rows = rows.Where(result);
        }

        if (GuideResult != AllGuides && _guideFilters.FirstOrDefault(filter => filter.Name == GuideResult).Keep is { } guide)
        {
            rows = rows.Where(guide);
        }

        var words = SearchText.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length > 0)
        {
            rows = rows.Where(row => words.All(word => row.Row.Cells.Any(work => work?.Name.Contains(word, StringComparison.OrdinalIgnoreCase) == true)));
        }

        _filtered = rows.ToList();
        _ = GoAsync(1);
    }

    private Task GoAsync(int page)
    {
        _page = Math.Max(1, page);
        Selected = null;
        Rows.Clear();
        if (_comparison is { } comparison)
        {
            foreach (var row in _filtered.Skip((_page - 1) * PageSize).Take(PageSize))
            {
                Rows.Add(new CompareRow(
                    ComparisonText.Kind(row.Row.Kind),
                    row.Name,
                    ComparisonText.Result(comparison, row),
                    Enumerable.Range(0, MaxColumns).Select(side => side < comparison.Sides.Count ? Cell(comparison, row, side) : new CompareCell(string.Empty, string.Empty, false)).ToList(),
                    Rows.Count % 2 == 1,
                    row));
            }
        }

        Raise(nameof(PageText));
        RefreshCommands();
        return Task.CompletedTask;
    }

    private static CompareCell Cell(Comparison comparison, ComparedRow row, int side)
    {
        if (row.Row.Cells[side] is not { } work)
        {
            return comparison.Sides[side].Knows(row.Row.Kind)
                ? new CompareCell(ComparisonText.Absent, "Does not have it.", true)
                : new CompareCell(ComparisonText.Unknown, "Unknown: this section was not imported.", true);
        }

        var text = work.Quality == VideoQuality.Unknown ? "Yes" : work.Quality.ToString();
        if (row.Row.Unsure && !SurelyNamed(row.Row, side))
        {
            text = "Maybe";
        }

        var guide = GuideOf(row, side);
        return new CompareCell(guide.Length == 0 ? text : $"{text} · {guide}", work.Name, true);
    }

    /// <summary>The row carries the name of its first work. Another one is sure only when it was surely matched with that.</summary>
    private static bool SurelyNamed(TitleRow row, int side)
    {
        var first = Enumerable.Range(0, row.Cells.Count).First(position => row.Cells[position] is not null);
        return side == first || row.Links.Any(link => (link.Match.Confirmed || link.Match.Level != MatchLevel.Unsure)
            && ((link.First == first && link.Second == side) || (link.First == side && link.Second == first)));
    }

    /// <summary>Empty when the source has no such channel, or its guide is unknown.</summary>
    private static string GuideOf(ComparedRow row, int side) => row.Guide?.Cells[side] is not { } cell
        ? string.Empty
        : cell.Rating is { } rating ? GuideText.Rating(rating.Rating) : "Guide unclear";

    private void ShowDetail()
    {
        Detail.Clear();
        Links.Clear();
        SelectedLink = null;
        if (_comparison is not { } comparison || _selected?.Row is not { } row)
        {
            return;
        }

        for (var side = 0; side < comparison.Sides.Count; side++)
        {
            Detail.Add(new DetailLine(comparison.Sides[side].Source.Name, Describe(comparison, row, side)));
        }

        if (ComparisonText.Guide(comparison, row) is { Length: > 0 } guide)
        {
            Detail.Add(new DetailLine("Guide", string.Join(" ", (row.Guide?.Agreements ?? [])
                .Select(pair => GuideText.Agreement(pair.Agreement, comparison.Sides[pair.First].Source.Name, comparison.Sides[pair.Second].Source.Name)).Prepend(guide + "."))));
        }

        foreach (var (link, near) in row.Row.Links.Select(static link => (link, false)).Concat(row.Row.Near.Select(static link => (link, true))))
        {
            if (link.Match is { A: { } a, B: { } b })
            {
                var (one, other) = (comparison.Sides[link.First].Source.Name, comparison.Sides[link.Second].Source.Name);
                Links.Add(new LinkRow(
                    near ? $"May also be: \"{a.Name}\" in {one} and \"{b.Name}\" in {other}. {link.Match.Reason}" : $"{one} and {other}: {link.Match.Reason}",
                    link.First, a.Key, link.Second, b.Key, link.Match.Confirmed ? true : null, Links.Count % 2 == 1));
            }
        }

        AddRejected(comparison, row);
        SelectedLink = Links.FirstOrDefault();
    }

    /// <summary>A "Not the same" leaves no link behind, so it is listed on its own. Otherwise it could only be forgotten with all the others.</summary>
    private void AddRejected(Comparison comparison, ComparedRow row)
    {
        var positions = comparison.Sides.Select(static (side, position) => (side.Source.Id, position)).ToDictionary(static side => side.Id, static side => side.position, StringComparer.Ordinal);
        foreach (var answer in comparison.Decisions.Where(static answer => !answer.Confirmed))
        {
            var (a, b) = (positions[answer.SourceA], positions[answer.SourceB]);
            if ((row.Row.Cells[a]?.Key == answer.KeyA || row.Row.Cells[b]?.Key == answer.KeyB)
                && comparison.Sides[a].Catalog.FindWork(answer.KeyA) is { } one && comparison.Sides[b].Catalog.FindWork(answer.KeyB) is { } other)
            {
                Links.Add(new LinkRow(
                    $"You said these are not the same: \"{one.Name}\" in {comparison.Sides[a].Source.Name} and \"{other.Name}\" in {comparison.Sides[b].Source.Name}.",
                    a, one.Key, b, other.Key, false, Links.Count % 2 == 1));
            }
        }
    }

    private static string Describe(Comparison comparison, ComparedRow row, int side)
    {
        if (row.Row.Cells[side] is not { } work)
        {
            return comparison.Sides[side].Knows(row.Row.Kind) ? "Does not have it." : "Unknown: this section was not imported.";
        }

        var parts = new List<string> { work.Name };
        if (!string.IsNullOrWhiteSpace(work.Group))
        {
            parts.Add($"group {work.Group}");
        }

        parts.Add($"quality {ComparisonText.Quality(work)}");
        parts.Add(work.Copies == 1 ? "1 entry" : $"{work.Copies} entries");
        if (row.Guide is not null && comparison.GuidesFrom is { } at)
        {
            parts.Add(row.Guide.Cells[side] switch
            {
                null => "guide unknown",
                { Rating: null } => "guide unclear: several guide channels fit",
                { Rating: { } rating } cell => string.Join(", ", new[]
                {
                    GuideText.Rating(rating.Rating).ToLowerInvariant(),
                    cell.Copies > 1 ? $"{cell.CopiesWithGuide} of {cell.Copies} copies have a guide" : string.Empty,
                    GuideText.LongestGap(rating) is { Length: > 0 } gap ? $"longest gap {gap}" : string.Empty,
                    GuideText.Reach(rating, at),
                }.Where(static text => text.Length > 0)),
            });
        }

        return string.Join("  ·  ", parts);
    }

    private void RefreshCommands()
    {
        foreach (var command in new[] { CompareCommand, ConfirmCommand, RejectCommand, ForgetCommand, ClearAnswersCommand, ExportCommand, ExportListCommand, NextPageCommand, PreviousPageCommand })
        {
            command.Refresh();
        }
    }

    private void Report(string message) => Status = message;
}
