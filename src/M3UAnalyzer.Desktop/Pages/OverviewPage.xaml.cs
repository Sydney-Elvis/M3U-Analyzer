using M3UAnalyzer.Application.ViewModels;

namespace M3UAnalyzer.Desktop.Pages;

public partial class OverviewPage : ContentPage
{
    private readonly OverviewViewModel _model;

    public OverviewPage(OverviewViewModel model)
    {
        InitializeComponent();
        BindingContext = _model = model;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _model.RefreshAsync();
    }

    private async void OnGoToSources(object? sender, EventArgs e) => await Shell.Current.GoToAsync("//Sources");
}
