namespace M3UAnalyzer.Application;

/// <summary>Where the app keeps its files on this computer.</summary>
public sealed class AppPaths
{
    private const string FolderName = "M3UAnalyzer";
    private const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    public AppPaths(string dataDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataDirectory);
        DataDirectory = Path.GetFullPath(dataDirectory);
    }

    public string DataDirectory { get; }

    public string DatabaseFile => Path.Combine(DataDirectory, "analyzer.db");

    public string EnvFile => Path.Combine(DataDirectory, ".env");

    public string TempDirectory => Path.Combine(DataDirectory, "tmp");

    /// <summary>
    /// Windows: %LOCALAPPDATA%. Mac: ~/Library/Application Support, spelled out because LocalApplicationData means
    /// ~/Documents in a Mac Catalyst app, and iCloud Drive can upload that folder.
    /// </summary>
    public static AppPaths ForCurrentUser()
    {
        var root = OperatingSystem.IsMacOS() || OperatingSystem.IsMacCatalyst()
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Application Support")
            : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return new AppPaths(Path.Combine(root, FolderName));
    }

    /// <summary>Creates the folders (owner-only on a Mac) and deletes downloads left behind by a crash.</summary>
    public void Prepare()
    {
        foreach (var directory in new[] { DataDirectory, TempDirectory })
        {
            if (OperatingSystem.IsWindows())
            {
                Directory.CreateDirectory(directory);
            }
            else
            {
                Directory.CreateDirectory(directory, OwnerOnly);
            }
        }

        foreach (var file in Directory.GetFiles(TempDirectory))
        {
            File.Delete(file);
        }
    }
}
