using M3UAnalyzer.Application.ViewModels;

namespace M3UAnalyzer.Desktop.Pages;

public partial class BrowsePage : ContentPage
{
    private readonly BrowseViewModel _model;
    private readonly IDispatcherTimer _typing;

    public BrowsePage(BrowseViewModel model)
    {
        // The timer comes first: binding the search box raises its TextChanged.
        _typing = Dispatcher.CreateTimer();
        _typing.Interval = TimeSpan.FromMilliseconds(300);
        _typing.IsRepeating = false;
        _typing.Tick += async (_, _) => await model.SearchCommand.ExecuteAsync(null);
        InitializeComponent();
        BindingContext = _model = model;
        model.Exported += async (_, notice) => await ExportDialog.ShowAsync(this, notice);
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _model.RefreshAsync();
    }

    private void OnSearchChanged(object? sender, TextChangedEventArgs e)
    {
        _typing.Stop();
        _typing.Start();
    }
}
