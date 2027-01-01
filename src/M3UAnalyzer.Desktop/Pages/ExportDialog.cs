using System.Diagnostics;
using M3UAnalyzer.Application.Exports;

namespace M3UAnalyzer.Desktop.Pages;

/// <summary>Says that an export ended, and offers to show the file in its folder.</summary>
internal static class ExportDialog
{
    public static async Task ShowAsync(Page page, ExportNotice notice)
    {
        if (notice.File is not { } file)
        {
            await page.DisplayAlertAsync(notice.Title, notice.Message, "Close");
            return;
        }

        var show = OperatingSystem.IsWindows() ? "Show in Explorer" : "Show in Finder";
        if (await page.DisplayAlertAsync(notice.Title, notice.Message, show, "Close") && !Reveal(file))
        {
            await page.DisplayAlertAsync("The folder could not be opened", $"The file is here:\n{file}", "Close");
        }
    }

    private static bool Reveal(string file)
    {
        try
        {
            // Explorer wants /select,"path" exactly so; "open" takes its arguments one by one.
            var start = OperatingSystem.IsWindows()
                ? new ProcessStartInfo("explorer.exe", $"/select,\"{file}\"")
                : new ProcessStartInfo("/usr/bin/open", new[] { "-R", file });
            start.UseShellExecute = false;
            using var process = Process.Start(start);
            return process is not null;
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException or PlatformNotSupportedException)
        {
            return false;
        }
    }
}
