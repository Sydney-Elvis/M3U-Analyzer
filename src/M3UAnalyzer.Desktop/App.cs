using M3UAnalyzer.Desktop.Pages;

namespace M3UAnalyzer.Desktop;

public sealed class App : Microsoft.Maui.Controls.Application
{
    private readonly IServiceProvider _services;

    public App(IServiceProvider services)
    {
        _services = services;
        Resources = Theme.Create();
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        var tabs = new TabBar();
        tabs.Items.Add(Tab<OverviewPage>("Overview"));
        tabs.Items.Add(Tab<SourcesPage>("Sources"));
        tabs.Items.Add(Tab<BrowsePage>("Browse"));
        tabs.Items.Add(Tab<ComparePage>("Compare"));
        var shell = new Shell { FlyoutBehavior = FlyoutBehavior.Disabled };
        shell.Items.Add(tabs);
        return new Window(shell) { Title = "M3U Analyzer", Width = 1400, Height = 900 };
    }

    private ShellContent Tab<TPage>(string title)
        where TPage : Page =>
        new() { Title = title, Route = title, ContentTemplate = new DataTemplate(() => _services.GetRequiredService<TPage>()) };
}
