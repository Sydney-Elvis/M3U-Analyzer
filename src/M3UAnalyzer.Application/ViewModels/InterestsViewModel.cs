using System.Collections.ObjectModel;
using M3UAnalyzer.Analysis.Interests;
using M3UAnalyzer.Analysis.Presentation;
using M3UAnalyzer.Application.Interests;
using M3UAnalyzer.Domain.Catalog;

namespace M3UAnalyzer.Application.ViewModels;

/// <summary>A heading, or something that can be picked.</summary>
public sealed class PickRow : ObservableObject
{
    private readonly Action<Pick, bool>? _changed;
    private bool _isPicked;

    internal PickRow(string heading) => Name = heading;

    internal PickRow(Pick pick, int channels, bool isPicked, Action<Pick, bool> changed)
    {
        Pick = pick;
        Name = pick.Name;
        Detail = channels == 1 ? "1 channel" : $"{DisplayFormatter.Count(channels)} channels";
        _isPicked = isPicked;
        _changed = changed;
    }

    public Pick? Pick { get; }

    public string Name { get; }

    public string Detail { get; } = string.Empty;

    public bool IsHeading => Pick is null;

    public bool IsChoice => Pick is not null;

    public bool IsPicked
    {
        get => _isPicked;
        set
        {
            if (Pick is { } pick && Set(ref _isPicked, value))
            {
                _changed?.Invoke(pick, value);
            }
        }
    }
}

/// <summary>Lets a person choose countries, regions and languages. Every change is saved at once.</summary>
public sealed class InterestsViewModel : ObservableObject
{
    private const int NamesShown = 4;

    private static readonly (PickKind Kind, string Title)[] Parts = [(PickKind.Language, "Languages"), (PickKind.Country, "Countries"), (PickKind.Region, "Regions")];

    private readonly InterestStore _store;
    private IReadOnlyCollection<InterestTally> _tallies = [];
    private bool _isOpen;
    private string _searchText = string.Empty;
    private string _status = string.Empty;

    public InterestsViewModel(InterestStore store)
    {
        _store = store;
        ToggleCommand = new AsyncCommand(_ => ShowAsync(!IsOpen), null, Report);
        CloseCommand = new AsyncCommand(_ => ShowAsync(false), null, Report);
        ClearCommand = new AsyncCommand(_ => ClearAsync(), _ => !_store.Current.IsEmpty, Report);
    }

    public ObservableCollection<PickRow> Rows { get; } = [];

    public AsyncCommand ToggleCommand { get; }

    public AsyncCommand CloseCommand { get; }

    public AsyncCommand ClearCommand { get; }

    public bool IsOpen { get => _isOpen; private set => Set(ref _isOpen, value); }

    /// <summary>Only set when something went wrong.</summary>
    public string Status { get => _status; private set => Set(ref _status, value); }

    /// <summary>The text of the button that opens the list.</summary>
    public string Summary
    {
        get
        {
            var names = _store.Current.Picks.Select(static pick => pick.Name).ToList();
            return names.Count == 0 ? "Choose what you're interested in…"
                : $"I'm interested in: {string.Join(", ", names.Take(NamesShown))}{(names.Count > NamesShown ? $" and {names.Count - NamesShown} more" : string.Empty)}";
        }
    }

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (Set(ref _searchText, value ?? string.Empty))
            {
                Fill();
            }
        }
    }

    /// <summary>What the sources contain decides what is offered.</summary>
    internal void Offer(IReadOnlyCollection<InterestTally> tallies)
    {
        var changed = !_tallies.SequenceEqual(tallies);
        _tallies = tallies;
        if (changed && IsOpen)
        {
            Fill();
        }
    }

    private Task ShowAsync(bool open)
    {
        if (open)
        {
            _searchText = string.Empty;
            Raise(nameof(SearchText));
            Fill();
        }

        IsOpen = open;
        return Task.CompletedTask;
    }

    private Task ClearAsync()
    {
        Save(PickSet.Empty);
        Fill();
        return Task.CompletedTask;
    }

    private void Change(Pick pick, bool picked)
    {
        try
        {
            var others = _store.Current.Picks.Where(other => other != pick);
            Save(new PickSet(picked ? others.Append(pick) : others));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Report($"Your choice could not be saved ({exception.GetType().Name}).");
            Fill();
        }
    }

    private void Save(PickSet picks)
    {
        _store.Save(picks);
        Status = string.Empty;
        Raise(nameof(Summary));
        ClearCommand.Refresh();
    }

    private void Fill()
    {
        Rows.Clear();
        foreach (var (kind, title) in Parts)
        {
            var rows = Pick.All.Where(pick => pick.Kind == kind)
                .Select(pick => (Pick: pick, Channels: Count(pick, ContentType.Live), Picked: _store.Current.Picks.Contains(pick)))
                .Where(item => item.Picked || item.Channels > 0 || Count(item.Pick, ContentType.Vod) > 0 || Count(item.Pick, ContentType.Series) > 0)
                .Where(item => item.Pick.Name.Contains(_searchText.Trim(), StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(static item => item.Channels).ThenBy(static item => item.Pick.Name, StringComparer.Ordinal)
                .ToList();
            if (rows.Count > 0)
            {
                Rows.Add(new PickRow(title));
                rows.ForEach(item => Rows.Add(new PickRow(item.Pick, item.Channels, item.Picked, Change)));
            }
        }
    }

    private int Count(Pick pick, ContentType type)
    {
        var alone = new PickSet([pick]);
        return _tallies.Sum(tally => tally.Count(type, alone, Interest.Mine));
    }

    private void Report(string message) => Status = message;
}
