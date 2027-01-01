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
        EnvDirectory = DataDirectory;
    }

    private AppPaths(string dataDirectory, string envDirectory)
        : this(dataDirectory) => EnvDirectory = envDirectory;

    public string DataDirectory { get; }

    public string DatabaseFile => Path.Combine(DataDirectory, "analyzer.db");

    /// <summary>The folder the .env file is read from: the data folder, unless a development build found one in the project.</summary>
    public string EnvDirectory { get; }

    public string EnvFile => Path.Combine(EnvDirectory, ".env");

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

    /// <summary>
    /// For development builds: if the program runs from inside this project and the project root has a .env file,
    /// read that one. It is never copied, so it cannot end up in build output or an installer.
    /// </summary>
    public AppPaths PreferProjectEnvFile(string startDirectory)
    {
        for (var folder = new DirectoryInfo(startDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "M3UAnalyzer.slnx")))
            {
                return File.Exists(Path.Combine(folder.FullName, ".env")) ? new AppPaths(DataDirectory, folder.FullName) : this;
            }
        }

        return this;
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
