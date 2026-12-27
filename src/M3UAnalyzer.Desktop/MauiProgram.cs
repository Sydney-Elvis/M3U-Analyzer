using M3UAnalyzer.Application;
using M3UAnalyzer.Desktop.Pages;

namespace M3UAnalyzer.Desktop;

public static class MauiProgram
{
    /// <summary>Set to use another data folder, for example when trying the app with made-up playlists.</summary>
    private const string DataFolderVariable = "M3UANALYZER_DATA";

    public static MauiApp CreateMauiApp()
    {
        var folder = Environment.GetEnvironmentVariable(DataFolderVariable);
        var paths = string.IsNullOrWhiteSpace(folder) ? AppPaths.ForCurrentUser() : new AppPaths(folder);

        var builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<App>();
#if WINDOWS
        // WinUI gives a checkbox a minimum width meant for one with its own caption; ours have a Label beside them.
        Microsoft.Maui.Handlers.CheckBoxHandler.Mapper.AppendToMapping("Compact", static (handler, _) => handler.PlatformView.MinWidth = 32);
#endif
        builder.Services.AddAnalyzer(paths);
        builder.Services.AddSingleton<SourcesPage>();
        builder.Services.AddSingleton<BrowsePage>();
        builder.Services.AddSingleton<OverviewPage>();
        var app = builder.Build();

        // The database must be ready before any page asks for it.
        Task.Run(() => app.Services.StartAnalyzerAsync(CancellationToken.None)).GetAwaiter().GetResult();
        return app;
    }
}
