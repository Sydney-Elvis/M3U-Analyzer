using System.Collections.ObjectModel;
using M3UAnalyzer.Analysis.Counts;
using M3UAnalyzer.Analysis.Matching;
using M3UAnalyzer.Analysis.Presentation;
using M3UAnalyzer.Domain.Catalog;

namespace M3UAnalyzer.Application.ViewModels;

/// <summary>One line of an opened number.</summary>
public sealed class DrillRow
{
    internal DrillRow(string title, string value, string detail, Func<DrillLevel>? next)
    {
        Title = title;
        Value = value;
        Detail = detail;
        Next = next;
    }

    public string Title { get; }

    /// <summary>A count, or the quality of an entry.</summary>
    public string Value { get; }

    public string Detail { get; }

    public bool CanOpen => Next is not null;

    public string Arrow => CanOpen ? "›" : string.Empty;

    public bool Shaded { get; internal set; }

    internal Func<DrillLevel>? Next { get; }
}

/// <summary>A step of the path at the top.</summary>
public sealed record DrillStep(string Title, int Depth);

/// <param name="Views">The ways to look at this level. The first is shown when it opens.</param>
internal sealed record DrillLevel(string Title, string Sentence, IReadOnlyList<(string Name, Func<List<DrillRow>> Rows)> Views);

/// <summary>Explains one number: its steps, its parts, its titles, and the entries as the provider wrote them.</summary>
public sealed class DrillViewModel : ObservableObject
{
    public const int PageSize = 200;

    private readonly List<DrillLevel> _levels = [];
    private List<DrillRow> _all = [];
    private IReadOnlyList<string> _views = [];
    private DrillRow? _selected;
    private string _source = string.Empty;
    private string _view = string.Empty;
    private string _status = string.Empty;
    private int _page = 1;
    private int _request;
    private bool _replacingViews;

    public DrillViewModel()
    {
        CloseCommand = new AsyncCommand(_ => CloseAsync(), null, Report);
        BackCommand = new AsyncCommand(_ => _levels.Count > 1 ? GoToAsync(_levels.Count - 2) : CloseAsync(), null, Report);
        GoToCommand = new AsyncCommand(step => step is DrillStep { Depth: var depth } ? GoToAsync(depth) : Task.CompletedTask, null, Report);
        NextPageCommand = new AsyncCommand(_ => ShowPage(_page + 1), _ => _page * PageSize < _all.Count, Report);
        PreviousPageCommand = new AsyncCommand(_ => ShowPage(_page - 1), _ => _page > 1, Report);
    }

    public bool IsOpen => _levels.Count > 0;

    public bool IsClosed => !IsOpen;

    /// <summary>Where we are, from the source down.</summary>
    public ObservableCollection<DrillStep> Path { get; } = [];

    public ObservableCollection<DrillRow> Rows { get; } = [];

    public string Sentence => _levels.Count == 0 ? string.Empty : _levels[^1].Sentence;

    public IReadOnlyList<string> Views { get => _views; private set => Set(ref _views, value); }

    public bool HasViews => _views.Count > 1;

    public string View
    {
        get => _view;
        set
        {
            if (value is not null && !_replacingViews && _views.Contains(value) && Set(ref _view, value))
            {
                _ = Guard(LoadAsync());
            }
        }
    }

    public string Status { get => _status; private set => Set(ref _status, value); }

    public AsyncCommand CloseCommand { get; }

    public AsyncCommand BackCommand { get; }

    public AsyncCommand GoToCommand { get; }

    public AsyncCommand NextPageCommand { get; }

    public AsyncCommand PreviousPageCommand { get; }

    /// <summary>Choosing a row opens it, if there is something behind it.</summary>
    public DrillRow? Selected
    {
        get => _selected;
        set
        {
            if (Set(ref _selected, value) && value is { CanOpen: true })
            {
                _ = Guard(OpenAsync(value));
            }
        }
    }

    public string PageText => _all.Count == 0
        ? "Nothing to show"
        : $"{DisplayFormatter.Count(((_page - 1) * PageSize) + 1)}–{DisplayFormatter.Count(Math.Min(_page * PageSize, _all.Count))} of {DisplayFormatter.Count(_all.Count)}";

    /// <summary>Opens a number. With <paramref name="part"/> it starts one step further, and the whole number stays in the path.</summary>
    public async Task OpenAsync(string source, CountCatalog catalog, CountNode node, string? part = null)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(node);
        _levels.Clear();
        _levels.Add(Level(catalog, node));
        if (node.Parts.FirstOrDefault(step => step.Title == part) is { } first)
        {
            _levels.Add(Level(catalog, first));
        }

        _source = source;
        await ShowLevelAsync();
    }

    public async Task OpenAsync(DrillRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (row.Next is { } next)
        {
            _levels.Add(next());
            await ShowLevelAsync();
        }
    }

    public Task CloseAsync()
    {
        _request++;
        _levels.Clear();
        _all = [];
        Path.Clear();
        Rows.Clear();
        _replacingViews = true;
        Views = [];
        _replacingViews = false;
        Raise(nameof(HasViews));
        Raise(nameof(IsOpen));
        Raise(nameof(IsClosed));
        return Task.CompletedTask;
    }

    private async Task GoToAsync(int depth)
    {
        if (depth >= 0 && depth < _levels.Count - 1)
        {
            _levels.RemoveRange(depth + 1, _levels.Count - depth - 1);
            await ShowLevelAsync();
        }
    }

    private async Task ShowLevelAsync()
    {
        Path.Clear();
        for (var depth = 0; depth < _levels.Count; depth++)
        {
            Path.Add(new DrillStep(depth == 0 ? $"{_source} › {_levels[depth].Title}" : $"› {_levels[depth].Title}", depth));
        }

        // A picker whose list is replaced picks an entry itself and writes it back. That is not the person's choice.
        _replacingViews = true;
        Views = _levels[^1].Views.Select(static view => view.Name).ToList();
        _replacingViews = false;
        _view = _levels[^1].Views[0].Name;
        Raise(nameof(View));
        Raise(nameof(HasViews));
        Raise(nameof(Sentence));
        Raise(nameof(IsOpen));
        Raise(nameof(IsClosed));
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        if (_levels.Count == 0)
        {
            return;
        }

        var request = ++_request;
        var build = _levels[^1].Views.First(view => view.Name == _view).Rows;
        var rows = await Task.Run(build);
        if (request == _request)
        {
            _all = rows;
            await ShowPage(1);
        }
    }

    private Task ShowPage(int page)
    {
        _page = Math.Max(1, page);
        _selected = null;
        Raise(nameof(Selected));
        Rows.Clear();
        foreach (var row in _all.Skip((_page - 1) * PageSize).Take(PageSize))
        {
            row.Shaded = Rows.Count % 2 == 1;
            Rows.Add(row);
        }

        Status = string.Empty;
        Raise(nameof(PageText));
        NextPageCommand.Refresh();
        PreviousPageCommand.Refresh();
        return Task.CompletedTask;
    }

    private static DrillLevel Level(CountCatalog catalog, CountNode node)
    {
        var views = new List<(string, Func<List<DrillRow>>)>();
        if (node.Parts.Count > 0)
        {
            views.Add(("Steps", () => Nodes(catalog, node.Parts, node.Entries.Count)));
        }

        if (node.Entries.Count > 0 || node.Parts.Count == 0)
        {
            views.Add(("Titles", () => Titles(catalog, node)));
            views.AddRange(CountTree.Splits(catalog, node).Select(split =>
                (SplitName(split), (Func<List<DrillRow>>)(() => Nodes(catalog, CountTree.Split(catalog, node, split), node.Count)))));
        }

        return new DrillLevel($"{node.Title}: {DisplayFormatter.Count(node.Count)}", node.Meaning, views);
    }

    private static string SplitName(CountSplit split) => split switch
    {
        CountSplit.Group => "By group",
        CountSplit.Content => "By kind of content",
        CountSplit.Country => "By country",
        CountSplit.Language => "By language",
        CountSplit.Quality => "By advertised quality",
        CountSplit.Year => "By year",
        _ => "By number of copies",
    };

    private static List<DrillRow> Nodes(CountCatalog catalog, IReadOnlyList<CountNode> nodes, int total) =>
        nodes.Select(node => new DrillRow(
            node.Title,
            DisplayFormatter.Count(node.Count),
            total > 0 && node.Count <= total ? DisplayFormatter.Percent(node.Count, total) : string.Empty,
            node.Count == 0 ? null : () => Level(catalog, node))).ToList();

    /// <summary>One line per title, by name. Entries that were left out stand for themselves.</summary>
    private static List<DrillRow> Titles(CountCatalog catalog, CountNode node)
    {
        var rows = new List<DrillRow>();
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        var works = new List<Work>();
        foreach (var position in node.Entries)
        {
            if (catalog.WorkOf(position) is not { } work)
            {
                rows.Add(Entry(catalog, position));
            }
            else if (!counts.TryAdd(work.Key, 1))
            {
                counts[work.Key]++;
            }
            else
            {
                works.Add(work);
            }
        }

        rows.AddRange(works.Select(work =>
        {
            var count = node.CountsTitles ? work.Copies : counts[work.Key];
            return new DrillRow(Name(work.Name), count == 1 ? "1 entry" : $"{DisplayFormatter.Count(count)} entries", work.Group ?? string.Empty, () => Entries(catalog, work));
        }));
        rows.Sort(static (one, other) => StringComparer.OrdinalIgnoreCase.Compare(one.Title, other.Title));
        return rows;
    }

    private static DrillLevel Entries(CountCatalog catalog, Work work) => new(
        Name(work.Name),
        "Every entry of this title, as the provider wrote it, and why it was counted here.",
        [("Entries", () => catalog.EntriesOf(work.Key).Select(position => Entry(catalog, position)).ToList())]);

    private static DrillRow Entry(CountCatalog catalog, int position)
    {
        var item = catalog.Items[position];
        var use = catalog.List.Entries[position];
        var reason = use.Outcome switch
        {
            EntryOutcome.Title => "Counted as the title: it comes first.",
            EntryOutcome.Copy => $"Extra copy: says the same as \"{catalog.WorkOf(position)?.Name}\".",
            EntryOutcome.Heading => "Left out as a heading: the name only decorates the list.",
            EntryOutcome.Event => "Left out as an event: the name is that of one dated event, or of an empty event slot.",
            EntryOutcome.Unreadable => "Left out: nothing is left of the name after removing symbols.",
            _ => "Left out: nobody says whether it is a channel, a movie or a series.",
        };
        return new DrillRow(
            Name(item.Title),
            use.Quality == VideoQuality.Unknown ? string.Empty : use.Quality.ToString(),
            string.IsNullOrWhiteSpace(item.Group) ? reason : $"{item.Group}  ·  {reason}",
            null);
    }

    private static string Name(string name) => string.IsNullOrWhiteSpace(name) ? "(no name)" : name;

    private async Task Guard(Task work)
    {
        try
        {
            await work;
        }
        catch (Exception exception)
        {
            Report($"Unexpected error ({exception.GetType().Name}).");
        }
    }

    private void Report(string message) => Status = message;
}
