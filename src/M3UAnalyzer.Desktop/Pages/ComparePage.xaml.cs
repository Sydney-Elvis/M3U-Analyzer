using M3UAnalyzer.Application.ViewModels;

namespace M3UAnalyzer.Desktop.Pages;

public partial class ComparePage : ContentPage
{
    private readonly CompareViewModel _model;

    public ComparePage(CompareViewModel model)
    {
        InitializeComponent();
        BindingContext = _model = model;
        model.Exported += async (_, notice) => await ExportDialog.ShowAsync(this, notice);
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _model.RefreshAsync();
    }

    private async void OnForgetAll(object? sender, EventArgs e)
    {
        if (_model.ClearAnswersCommand.CanExecute(null)
            && await DisplayAlertAsync("Forget all answers", $"This deletes {Answers(_model.AnswerCount)} about any two of the sources on this page.", "Forget", "Keep"))
        {
            await _model.ClearAnswersCommand.ExecuteAsync(null);
        }
    }

    private static string Answers(int count) => count == 1 ? "1 answer" : $"{count:N0} answers";
}
