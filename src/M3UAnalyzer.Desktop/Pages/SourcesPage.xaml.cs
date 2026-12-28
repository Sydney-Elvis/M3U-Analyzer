using M3UAnalyzer.Application.ViewModels;

namespace M3UAnalyzer.Desktop.Pages;

public partial class SourcesPage : ContentPage
{
    private readonly SourcesViewModel _model;
    private bool _started;

    public SourcesPage(SourcesViewModel model)
    {
        InitializeComponent();
        BindingContext = _model = model;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (!_started)
        {
            _started = true;
            await _model.InitializeAsync();
        }
    }

    private async void OnImport(object? sender, EventArgs e)
    {
        if (sender is Button { BindingContext: SourceRow row })
        {
            await _model.ImportCommand.ExecuteAsync(row);
        }
    }

    private async void OnGuide(object? sender, EventArgs e)
    {
        if (sender is Button { BindingContext: SourceRow row })
        {
            await _model.GuideCommand.ExecuteAsync(row);
        }
    }

    private async void OnCopyGuideFigures(object? sender, EventArgs e) => await Clipboard.Default.SetTextAsync(_model.GuideFigures);

    private async void OnDelete(object? sender, EventArgs e)
    {
        if (sender is Button { BindingContext: SourceRow row }
            && await DisplayAlertAsync("Delete source", $"Delete {row.Name} and everything imported from it?", "Delete", "Keep"))
        {
            await _model.DeleteCommand.ExecuteAsync(row);
        }
    }
}
