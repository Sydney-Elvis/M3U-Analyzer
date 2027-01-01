using System.Collections.ObjectModel;
using M3UAnalyzer.Application.Catalog;
using M3UAnalyzer.Application.Exports;
using M3UAnalyzer.Application.Guides;
using M3UAnalyzer.Data.Catalog;
using M3UAnalyzer.Data.Sources;
using M3UAnalyzer.Domain.Catalog;
using M3UAnalyzer.Domain.Sources;

namespace M3UAnalyzer.Application.ViewModels;

public sealed class GroupRow(long id, string name, ContentType type, int count) : ObservableObject
{
    private bool _isSelected;

    public long Id { get; } = id;

    public string Name { get; } = name;

    public ContentType Type { get; } = type;

    public int Count { get; } = count;

    public string Detail => $"{BrowseViewModel.TypeName(Type)} · {Count:N0}";

    public bool IsSelected { get => _isSelected; set => Set(ref _isSelected, value); }
}

public sealed record DetailLine(string Label, string Value);

/// <summary>Look through one source: groups on one side, entries on the other.</summary>
public sealed class BrowseViewModel : ObservableObject
{
    public const int PageSize = 200;

    private const string AllTypes = "All types";
    private const string AnyQuality = "Any quality";

    private readonly SourceRepository _sources;
    private readonly CatalogQueries _queries;
    private readonly CatalogIndexer _indexer;
    private readonly GuideQueries _guides;
    private readonly CatalogExporter _exporter;
    private readonly TimeProvider _time;
    private List<GroupRow> _allGroups = [];
    private SourceSummary? _source;
    private string _type = AllTypes;
    private string _quality = AnyQuality;
    private bool _sortByTitle;
    private bool _hideSelected;
    private string _searchText = string.Empty;
    private string _groupSearchText = string.Empty;
    private int _page = 1;
    private int _total;
    private int _request;
    private string _status = "Choose a source.";
    private CatalogListItem? _selectedItem;
    private bool _isExporting;

    public BrowseViewModel(SourceRepository sources, CatalogQueries queries, CatalogIndexer indexer, GuideQueries guides, CatalogExporter exporter, AppPaths paths, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(paths);
        _sources = sources;
        _queries = queries;
        _indexer = indexer;
        _guides = guides;
        _exporter = exporter;
        _time = time;
        ExportFolder = Path.Combine(paths.DataDirectory, "exports");
        ExportCommand = new AsyncCommand(_ => ExportAsync(), _ => !IsExporting && _source?.CurrentSnapshotId is not null, Report);
        NextPageCommand = new AsyncCommand(_ => GoAsync(_page + 1), _ => _page * PageSize < _total, Report);
        PreviousPageCommand = new AsyncCommand(_ => GoAsync(_page - 1), _ => _page > 1, Report);
        SearchCommand = new AsyncCommand(_ => GoAsync(1), null, Report);
        ClearGroupsCommand = new AsyncCommand(_ => ClearGroupsAsync(), null, Report);
    }

    /// <summary>Raised when an export ends, well or not.</summary>
    public event EventHandler<ExportNotice>? Exported;

    /// <summary>Where Export writes. The window points this somewhere easy to find.</summary>
    public string ExportFolder { get; set; }

    public ObservableCollection<SourceSummary> Sources { get; } = [];

    public ObservableCollection<GroupRow> Groups { get; } = [];

    public ObservableCollection<CatalogListItem> Items { get; } = [];

    public ObservableCollection<DetailLine> Detail { get; } = [];

    public IReadOnlyList<string> Types { get; } = [AllTypes, "Live", "Movies", "Series", "Unknown type"];

    public IReadOnlyList<string> Qualities { get; } = [AnyQuality, "SD", "HD", "FHD", "UHD", "Unknown"];

    public AsyncCommand NextPageCommand { get; }

    public AsyncCommand PreviousPageCommand { get; }

    public AsyncCommand SearchCommand { get; }

    public AsyncCommand ClearGroupsCommand { get; }

    /// <summary>Exports every group and every entry of the chosen source, whatever the filters show.</summary>
    public AsyncCommand ExportCommand { get; }

    public bool IsExporting
    {
        get => _isExporting;
        private set
        {
            if (Set(ref _isExporting, value))
            {
                ExportCommand.Refresh();
            }
        }
    }

    public string Status { get => _status; private set => Set(ref _status, value); }

    /// <summary>Set through <see cref="SelectSourceAsync"/> from code that needs to wait.</summary>
    public SourceSummary? Source
    {
        get => _source;
        set
        {
            if (value is not null && value != _source)
            {
                _ = Guard(SelectSourceAsync(value));
            }
        }
    }

    public string Type
    {
        get => _type;
        set
        {
            if (value is not null && Set(ref _type, value))
            {
                ShowGroups();
                _ = Guard(GoAsync(1));
            }
        }
    }

    public string Quality
    {
        get => _quality;
        set
        {
            if (value is not null && Set(ref _quality, value))
            {
                _ = Guard(GoAsync(1));
            }
        }
    }

    public bool SortByTitle
    {
        get => _sortByTitle;
        set
        {
            if (Set(ref _sortByTitle, value))
            {
                _ = Guard(GoAsync(1));
            }
        }
    }

    public bool HideSelected
    {
        get => _hideSelected;
        set
        {
            if (Set(ref _hideSelected, value))
            {
                _ = Guard(GoAsync(1));
            }
        }
    }

    /// <summary>The page runs <see cref="SearchCommand"/> after a short pause in typing.</summary>
    public string SearchText { get => _searchText; set => Set(ref _searchText, value ?? string.Empty); }

    public string GroupSearchText
    {
        get => _groupSearchText;
        set
        {
            if (Set(ref _groupSearchText, value ?? string.Empty))
            {
                ShowGroups();
            }
        }
    }

    public CatalogListItem? SelectedItem
    {
        get => _selectedItem;
        set
        {
            if (Set(ref _selectedItem, value))
            {
                _ = Guard(ShowDetailAsync(value));
            }
        }
    }

    public string PageText => _total == 0
        ? "No entries"
        : $"{(((_page - 1) * PageSize) + 1):N0}–{Math.Min(_page * PageSize, _total):N0} of {_total:N0}";

    public int SelectedGroupCount => _allGroups.Count(static group => group.IsSelected);

    public static string TypeName(ContentType type) => type switch
    {
        ContentType.Vod => "Movie",
        ContentType.Unknown => "Unknown type",
        _ => type.ToString(),
    };

    /// <summary>Reloads the source list, keeping the chosen source when it still has a catalog.</summary>
    public Task RefreshAsync() => Guard(ReloadAsync());

    private async Task ReloadAsync()
    {
        var sources = await Task.Run(() => _sources.ListAsync(CancellationToken.None));
        var withCatalog = sources.Where(static source => source.CurrentSnapshotId is not null).ToList();
        Sources.Clear();
        foreach (var source in withCatalog)
        {
            Sources.Add(source);
        }

        var keep = withCatalog.FirstOrDefault(source => source.Id == _source?.Id) ?? withCatalog.FirstOrDefault();
        if (keep is null)
        {
            _source = null;
            _allGroups = [];
            Groups.Clear();
            Items.Clear();
            Detail.Clear();
            _total = 0;
            RaisePage();
            Status = "Import a source first.";
        }
        else if (keep.CurrentSnapshotId != _source?.CurrentSnapshotId)
        {
            await SelectSourceAsync(keep);
        }
        else
        {
            _source = keep;
        }

        Raise(nameof(Source));
        ExportCommand.Refresh();
    }

    public async Task SelectSourceAsync(SourceSummary source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (source.CurrentSnapshotId is not { } snapshotId)
        {
            return;
        }

        _source = source;
        Raise(nameof(Source));
        ExportCommand.Refresh();
        var request = ++_request;
        Items.Clear();
        Detail.Clear();
        var progress = new Progress<string>(step =>
        {
            if (request == _request)
            {
                Status = step + "…";
            }
        });
        Status = "Loading…";
        var groups = await Task.Run(async () =>
        {
            await _indexer.EnsureAsync(snapshotId, progress, CancellationToken.None);
            return await _queries.GetGroupsAsync(snapshotId, null, CancellationToken.None);
        });
        if (_source?.CurrentSnapshotId != snapshotId)
        {
            return;
        }

        _allGroups = groups.Select(static group => new GroupRow(group.GroupId, group.RawName, group.ContentType, group.ItemCount)).ToList();
        foreach (var group in _allGroups)
        {
            group.PropertyChanged += (_, _) =>
            {
                Raise(nameof(SelectedGroupCount));
                _ = Guard(GoAsync(1));
            };
        }

        Raise(nameof(SelectedGroupCount));
        ShowGroups();
        await GoAsync(1);
    }

    private async Task ExportAsync()
    {
        if (_source is not { } source)
        {
            return;
        }

        ExportNotice notice;
        IsExporting = true;
        Status = "Exporting…";
        try
        {
            var files = await Task.Run(() => _exporter.WriteAsync(source, ExportFolder, _time.GetLocalNow(), null, CancellationToken.None));
            notice = ExportNotice.Done($"{source.Name}: {files.GroupCount:N0} groups and {files.EntryCount:N0} entries exported.", files.Groups, files.Entries);
            Status = $"Exported to {ExportFolder}";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            notice = ExportNotice.Failed(ExportFolder);
            Status = "The export failed.";
        }
        finally
        {
            IsExporting = false;
        }

        Exported?.Invoke(this, notice);
    }

    public async Task GoAsync(int page)
    {
        if (_source?.CurrentSnapshotId is not { } snapshotId)
        {
            return;
        }

        var request = ++_request;
        var query = new CatalogQuery(
            snapshotId,
            SelectedType(),
            _allGroups.Where(static group => group.IsSelected).Select(static group => group.Id).ToList(),
            HideSelected,
            SearchText,
            Enum.TryParse<VideoQuality>(Quality, out var quality) ? quality : null,
            SortByTitle ? CatalogSort.Title : CatalogSort.Ordinal,
            Math.Max(1, page),
            PageSize);
        var result = await Task.Run(() => _queries.QueryAsync(query, CancellationToken.None));
        if (request != _request)
        {
            return;
        }

        _page = result.Page;
        _total = result.TotalCount;
        Items.Clear();
        foreach (var item in result.Items)
        {
            Items.Add(item);
        }

        RaisePage();
        Status = string.Empty;
    }

    public async Task ShowDetailAsync(CatalogListItem? selected)
    {
        Detail.Clear();
        if (selected is null)
        {
            return;
        }

        var (item, guide) = await Task.Run(async () => (
            await _queries.GetItemAsync(selected.ItemId, CancellationToken.None),
            await _guides.GetItemGuideAsync(selected.ItemId, CancellationToken.None)));
        if (item is null || _selectedItem != selected)
        {
            return;
        }

        Detail.Clear();
        Add("Name from provider", item.RawTitle.Length == 0 ? "(empty)" : item.RawTitle);
        Add("Type", $"{TypeName(item.ContentType)} ({Basis(item.ContentTypeBasis)})");
        Add("Groups", string.Join(", ", item.GroupNames));
        Add("Guide id", item.TvgId);
        Add("Guide name", item.TvgName);
        foreach (var line in guide is null ? [] : GuideText.Describe(guide))
        {
            Add(line.Label, line.Value);
        }

        Add("Provider id", item.ProviderItemId);
        Add("Year", item.Year?.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Add("File type", item.ContainerExtension);
        foreach (var attribute in item.Attributes.OrderBy(static pair => pair.Key, StringComparer.Ordinal))
        {
            Add(attribute.Key, attribute.Value);
        }

        Add("Read from the name: quality", item.Quality == VideoQuality.Unknown ? null : item.Quality.ToString());
        Add("Read from the name: prefix", item.Prefix);
        Add("Read from the name: feed", item.Feed);
        Add("Read from the name: region", item.RegionTags);
        Add("Read from the name: time shift", item.TimeShiftHours?.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Add("Compared as", item.BaseKey);
    }

    private static string Basis(ContentTypeBasis basis) => basis switch
    {
        ContentTypeBasis.ProviderDeclared => "stated by the provider",
        ContentTypeBasis.UrlInferred => "worked out from the address",
        _ => "assumed",
    };

    private void Add(string label, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            Detail.Add(new DetailLine(label, value));
        }
    }

    private ContentType? SelectedType() => Type switch
    {
        "Live" => ContentType.Live,
        "Movies" => ContentType.Vod,
        "Series" => ContentType.Series,
        "Unknown type" => ContentType.Unknown,
        _ => null,
    };

    private void ShowGroups()
    {
        var type = SelectedType();
        var words = GroupSearchText.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Groups.Clear();
        foreach (var group in _allGroups.Where(group => (type is null || group.Type == type)
            && words.All(word => group.Name.Contains(word, StringComparison.OrdinalIgnoreCase))))
        {
            Groups.Add(group);
        }
    }

    private Task ClearGroupsAsync()
    {
        foreach (var group in _allGroups.Where(static group => group.IsSelected))
        {
            group.IsSelected = false;
        }

        return GoAsync(1);
    }

    private void RaisePage()
    {
        Raise(nameof(PageText));
        NextPageCommand.Refresh();
        PreviousPageCommand.Refresh();
    }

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
