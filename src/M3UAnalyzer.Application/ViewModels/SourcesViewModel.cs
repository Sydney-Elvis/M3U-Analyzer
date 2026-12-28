using System.Collections.ObjectModel;
using M3UAnalyzer.Analysis.Presentation;
using M3UAnalyzer.Application.Connections;
using M3UAnalyzer.Application.Imports;
using M3UAnalyzer.Data.Catalog;
using M3UAnalyzer.Data.Sources;
using M3UAnalyzer.Domain.Imports;
using M3UAnalyzer.Domain.Sources;

namespace M3UAnalyzer.Application.ViewModels;

public sealed record SourceRow(string Id, string Name, string Location, string LastImport, string Guide, bool HasLogin, bool Shaded = false);

/// <summary>Add, import and delete sources. Logins stay in <see cref="SessionConnections"/>.</summary>
public sealed class SourcesViewModel : ObservableObject
{
    private readonly AppPaths _paths;
    private readonly SourceRepository _sources;
    private readonly SessionConnections _session;
    private readonly ImportService _imports;
    private readonly SnapshotReportQueries _reports;
    private readonly GuideQueries _guides;
    private readonly TimeProvider _time;
    private readonly Dictionary<string, string> _figures = new(StringComparer.Ordinal);
    private CancellationTokenSource? _cancel;
    private bool _isBusy;
    private string _status = string.Empty;
    private string _name = string.Empty;
    private string _kind = XtreamKind;
    private string _address = string.Empty;
    private string _guide = string.Empty;
    private string _username = string.Empty;
    private string _password = string.Empty;
    private bool _includeVod = true;
    private bool _includeSeries = true;
    private bool _local;

    public const string XtreamKind = "Xtream login";
    public const string PlaylistKind = "Playlist link";
    public const string FileKind = "Playlist file";

    public SourcesViewModel(AppPaths paths, SourceRepository sources, SessionConnections session, ImportService imports, SnapshotReportQueries reports, GuideQueries guides, TimeProvider time)
    {
        _paths = paths;
        _sources = sources;
        _session = session;
        _imports = imports;
        _reports = reports;
        _guides = guides;
        _time = time;
        LoadEnvCommand = new AsyncCommand(_ => LoadEnvAsync(), _ => !IsBusy, Report);
        AddCommand = new AsyncCommand(_ => AddAsync(), _ => !IsBusy, Report);
        ImportCommand = new AsyncCommand(row => ImportAsync(row is SourceRow source ? [source] : []), _ => !IsBusy, Report);
        ImportAllCommand = new AsyncCommand(_ => ImportAsync([.. Sources.Where(static row => row.HasLogin)]), _ => !IsBusy, Report);
        GuideCommand = new AsyncCommand(row => row is SourceRow source ? ImportGuideAsync(source) : Task.CompletedTask, _ => !IsBusy, Report);
        DeleteCommand = new AsyncCommand(row => row is SourceRow source ? DeleteAsync(source) : Task.CompletedTask, _ => !IsBusy, Report);
        CancelCommand = new AsyncCommand(_ => CancelAsync(), _ => IsBusy);
    }

    public ObservableCollection<SourceRow> Sources { get; } = [];

    public IReadOnlyList<string> Kinds { get; } = [XtreamKind, PlaylistKind, FileKind];

    public string EnvFile => _paths.EnvFile;

    public AsyncCommand LoadEnvCommand { get; }

    public AsyncCommand AddCommand { get; }

    public AsyncCommand ImportCommand { get; }

    public AsyncCommand ImportAllCommand { get; }

    /// <summary>Fetches one source's guide again without its catalog.</summary>
    public AsyncCommand GuideCommand { get; }

    public AsyncCommand DeleteCommand { get; }

    public AsyncCommand CancelCommand { get; }

    public string Status { get => _status; private set => Set(ref _status, value); }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (Set(ref _isBusy, value))
            {
                foreach (var command in new[] { LoadEnvCommand, AddCommand, ImportCommand, ImportAllCommand, GuideCommand, DeleteCommand, CancelCommand })
                {
                    command.Refresh();
                }
            }
        }
    }

    public string Name { get => _name; set => Set(ref _name, value); }

    public string Kind
    {
        get => _kind;
        set
        {
            if (Set(ref _kind, value))
            {
                Raise(nameof(IsXtream));
                Raise(nameof(IsFile));
                Raise(nameof(AddressLabel));
                Raise(nameof(GuideLabel));
            }
        }
    }

    public bool IsXtream => Kind == XtreamKind;

    public bool IsFile => Kind == FileKind;

    public string AddressLabel => Kind switch
    {
        PlaylistKind => "Playlist link",
        FileKind => "Full path of the file",
        _ => "Server address, for example http://server:8080",
    };

    public string Address { get => _address; set => Set(ref _address, value); }

    /// <summary>SECRET while it is being typed, like a login. An address or a full file path.</summary>
    public string Guide { get => _guide; set => Set(ref _guide, value); }

    public string GuideLabel => IsXtream
        ? "Guide link or file (empty: the provider's own guide)"
        : "Guide link or file (optional)";

    /// <summary>Figures of every guide read since the app was opened, for passing on. No address and no login.</summary>
    public string GuideFigures => string.Join('\n', _figures.Values);

    public bool HasGuideFigures => _figures.Count > 0;

    public string Username { get => _username; set => Set(ref _username, value); }

    public string Password { get => _password; set => Set(ref _password, value); }

    public bool IncludeVod { get => _includeVod; set => Set(ref _includeVod, value); }

    public bool IncludeSeries { get => _includeSeries; set => Set(ref _includeSeries, value); }

    public bool Local { get => _local; set => Set(ref _local, value); }

    /// <summary>Picks up the .env file, then lists the sources.</summary>
    public async Task InitializeAsync()
    {
        try
        {
            if (File.Exists(_paths.EnvFile))
            {
                await LoadEnvAsync();
            }
            else
            {
                await RefreshAsync();
            }
        }
        catch (Exception exception)
        {
            Report($"Unexpected error ({exception.GetType().Name}).");
        }
    }

    public async Task RefreshAsync()
    {
        var (sources, latest, guides) = await Task.Run(async () => (
            await _sources.ListAsync(CancellationToken.None),
            await _reports.GetLatestImportsAsync(CancellationToken.None),
            await _guides.GetOverviewsAsync(CancellationToken.None)));
        Sources.Clear();
        foreach (var source in sources)
        {
            var text = "Never imported";
            if (latest.TryGetValue(source.Id, out var import))
            {
                var age = DisplayFormatter.Age(import.StartedUtc, _time.GetUtcNow().UtcDateTime);
                text = $"{import.Status} {age}, {DisplayFormatter.Count(import.ItemsInCurrent)} entries in the catalog";
                if (import.Error is not null)
                {
                    text += $". {import.Error}";
                }
            }

            Sources.Add(new SourceRow(source.Id, source.Name, source.DisplayLocation, text, GuideText(guides.GetValueOrDefault(source.Id)), _session.TryGet(source.Id, out _), Sources.Count % 2 == 1));
        }
    }

    private string GuideText(GuideOverview? guide) => guide switch
    {
        null => string.Empty,
        { ReadUtc: { } read } => $"Guide read {DisplayFormatter.Age(read, _time.GetUtcNow().UtcDateTime)}, {DisplayFormatter.Count(guide.Channels)} channels. "
            + $"{DisplayFormatter.Count(guide.Linked)} of {DisplayFormatter.Count(guide.LiveEntries)} live entries have a guide channel ({DisplayFormatter.Percent(guide.Linked, guide.LiveEntries)})."
            + (guide.CutOff ? " The guide was damaged or incomplete, so some of it is missing." : string.Empty),
        { Status: SectionStatus.Failed } => $"Guide failed. {guide.Error}",
        { Status: SectionStatus.NotRequested } => "No guide. Add the source again with a guide link or file.",
        _ => "Guide not read yet",
    };

    private async Task LoadEnvAsync()
    {
        var env = await Task.Run(() => EnvConnectionReader.Load(_paths.DataDirectory));
        foreach (var connection in env.Connections)
        {
            await SaveAsync(connection);
        }

        await RefreshAsync();
        var summary = $"Loaded {env.Connections.Count} source(s) from the .env file.";
        Status = env.Problems.Count == 0 ? summary : $"{summary} {string.Join(' ', env.Problems)}";
    }

    private async Task AddAsync()
    {
        SourceConnection connection;
        try
        {
            connection = Kind switch
            {
                PlaylistKind => SourceConnection.ForPlaylistUrl(Name, Address, Local),
                FileKind => SourceConnection.ForPlaylistFile(Name, Address),
                _ => SourceConnection.ForXtream(Name, Address, Username, Password, IncludeVod, IncludeSeries, Local),
            };
            var isLink = Guide.Contains("://", StringComparison.Ordinal);
            connection = connection.WithGuide(isLink ? Guide : null, isLink ? null : Guide);
        }
        catch (SourceValidationException exception)
        {
            Status = exception.Message;
            return;
        }

        await SaveAsync(connection);
        Name = Address = Guide = Username = Password = string.Empty;
        await RefreshAsync();
        Status = $"Saved {connection.Name}. Choose Import to fetch its catalog.";
    }

    private async Task SaveAsync(SourceConnection connection)
    {
        var id = await Task.Run(() => _sources.SaveAsync(connection, CancellationToken.None));
        _session.Set(id, connection);
    }

    private Task ImportAsync(IReadOnlyList<SourceRow> rows) => RunAsync(rows, async (row, connection, progress, cancellationToken) =>
    {
        var result = await _imports.ImportAsync(row.Id, connection, progress, cancellationToken);
        var catalog = result.Error ?? result.Status.ToString();
        return (result.Guide is { } guide ? $"{catalog}, {guide.Message}" : catalog, result.Guide?.Figures);
    });

    private Task ImportGuideAsync(SourceRow row) => RunAsync([row], async (_, connection, progress, cancellationToken) =>
    {
        var source = (await _sources.ListAsync(cancellationToken)).FirstOrDefault(source => source.Id == row.Id);
        if (source?.CurrentSnapshotId is not { } snapshotId)
        {
            return ("import its catalog first", null);
        }

        var result = await _imports.ImportGuideAsync(snapshotId, connection, progress, cancellationToken);
        return (result.Message, result.Figures);
    });

    /// <summary>Does the work for one source after another, with progress and Cancel.</summary>
    private async Task RunAsync(
        IReadOnlyList<SourceRow> rows,
        Func<SourceRow, SourceConnection, IProgress<string>, CancellationToken, Task<(string Message, string? Figures)>> work)
    {
        IsBusy = true;
        using var cancel = new CancellationTokenSource();
        _cancel = cancel;
        var messages = new List<string>();
        try
        {
            foreach (var row in rows)
            {
                if (cancel.IsCancellationRequested)
                {
                    break;
                }

                if (!_session.TryGet(row.Id, out var connection))
                {
                    messages.Add($"{row.Name}: enter its login again (add it with the same name) or load the .env file.");
                    continue;
                }

                var progress = new Progress<string>(step =>
                {
                    if (IsBusy)
                    {
                        Status = $"{row.Name}: {step}…";
                    }
                });
                Status = $"{row.Name}: starting…";
                var (message, figures) = await Task.Run(() => work(row, connection, progress, cancel.Token));
                messages.Add($"{row.Name}: {message}");
                if (figures is not null)
                {
                    _figures[row.Id] = figures;
                    Raise(nameof(GuideFigures));
                    Raise(nameof(HasGuideFigures));
                }
            }

            IsBusy = false;
            Status = string.Join("  ", messages);
        }
        finally
        {
            _cancel = null;
            IsBusy = false;
            await RefreshAsync();
        }
    }

    private Task CancelAsync()
    {
        _cancel?.Cancel();
        Status = "Cancelling…";
        return Task.CompletedTask;
    }

    private async Task DeleteAsync(SourceRow row)
    {
        IsBusy = true;
        try
        {
            await Task.Run(() => _sources.DeleteAsync(row.Id, CancellationToken.None));
            _session.Remove(row.Id);
            await RefreshAsync();
            Status = $"Deleted {row.Name} and its imports.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void Report(string message) => Status = message;
}
