using M3UAnalyzer.Application;
using M3UAnalyzer.Application.ViewModels;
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

#if DEBUG
        // Not with another data folder: a practice run must never pick up real logins.
        if (string.IsNullOrWhiteSpace(folder))
        {
            paths = paths.PreferProjectEnvFile(AppContext.BaseDirectory);
        }
#endif

        var builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<App>();
#if WINDOWS
        // WinUI gives a checkbox a minimum width meant for one with its own caption; ours have a Label beside them.
        Microsoft.Maui.Handlers.CheckBoxHandler.Mapper.AppendToMapping("Compact", static (handler, _) => handler.PlatformView.MinWidth = 32);
#elif MACCATALYST
        // After a garbage collection MAUI no longer finds the hover text it gave a label, and adds a second one next to it.
        // Remove what is there first, or the old provider's examples stay after another provider is chosen.
        Microsoft.Maui.Handlers.LabelHandler.Mapper.PrependToMapping(nameof(IToolTipElement.ToolTip), static (handler, _) =>
        {
            foreach (var interaction in handler.PlatformView.Interactions)
            {
                if (ObjCRuntime.Runtime.GetNSObject(interaction.Handle)?.Class.Name == "UIToolTipInteraction")
                {
                    handler.PlatformView.RemoveInteraction(interaction);
                }
            }
        });
#endif
        builder.Services.AddAnalyzer(paths);
        builder.Services.AddSingleton<SourcesPage>();
        builder.Services.AddSingleton<BrowsePage>();
        builder.Services.AddSingleton<OverviewPage>();
        builder.Services.AddSingleton<ComparePage>();
        var app = builder.Build();

        // Exports go somewhere easy to find, unless the app is being tried with another data folder.
        if (string.IsNullOrWhiteSpace(folder))
        {
            app.Services.GetRequiredService<CompareViewModel>().ExportFolder = app.Services.GetRequiredService<BrowseViewModel>().ExportFolder =
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "M3UAnalyzer");
        }

        // The database must be ready before any page asks for it.
        Task.Run(() => app.Services.StartAnalyzerAsync(CancellationToken.None)).GetAwaiter().GetResult();
        return app;
    }
}
