using M3UAnalyzer.Application.ViewModels;

namespace M3UAnalyzer.Desktop.Pages;

public partial class ComparePage : ContentPage
{
    private readonly CompareViewModel _model;

    public ComparePage(CompareViewModel model)
    {
        InitializeComponent();
        BindingContext = _model = model;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _model.RefreshAsync();
    }

    private async void OnForgetAll(object? sender, EventArgs e)
    {
        if (_model.ClearAnswersCommand.CanExecute(null)
            && await DisplayAlertAsync("Forget all answers", "Forget every Same and Not the same you gave for these two sources?", "Forget", "Keep"))
        {
            await _model.ClearAnswersCommand.ExecuteAsync(null);
        }
    }
}
