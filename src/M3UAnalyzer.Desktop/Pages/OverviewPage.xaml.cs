using M3UAnalyzer.Application.ViewModels;

namespace M3UAnalyzer.Desktop.Pages;

public partial class OverviewPage : ContentPage
{
    private readonly ReportViewModel _model;

    public OverviewPage(ReportViewModel model)
    {
        InitializeComponent();
        BindingContext = _model = model;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _model.RefreshAsync();
    }
}
