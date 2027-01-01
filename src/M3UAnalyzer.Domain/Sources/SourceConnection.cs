namespace M3UAnalyzer.Domain.Sources;

/// <summary>
/// Everything needed to reach one source, including its login. Lives in memory only: never store, log or serialize it.
/// Use <see cref="DisplayLocation"/> for anything a person or the database sees.
/// </summary>
public sealed class SourceConnection
{
    public const int MaxNameLength = 100;

    private SourceConnection(string name, SourceKind kind, string location, string displayLocation)
    {
        Name = name;
        Kind = kind;
        Location = location;
        DisplayLocation = displayLocation;
    }

    public string Name { get; }

    public SourceKind Kind { get; }

    /// <summary>SECRET. Playlist URL, playlist file path, or Xtream server URL.</summary>
    public string Location { get; }

    /// <summary>Safe to store and show: scheme, host and port for URLs; the file name for files.</summary>
    public string DisplayLocation { get; }

    /// <summary>SECRET. Set only for Xtream sources.</summary>
    public XtreamCredentials? Xtream { get; private init; }

    public bool IncludeVod { get; private init; }

    public bool IncludeSeries { get; private init; }

    /// <summary>True when the user said this source is on their own network.</summary>
    public bool AllowPrivateNetwork { get; private init; }

    /// <summary>SECRET. Guide URL or guide file path given by the user, or null. An Xtream source without one uses the provider's guide.</summary>
    public string? GuideLocation { get; private set; }

    /// <summary>True when <see cref="GuideLocation"/> is a file path.</summary>
    public bool GuideIsFile { get; private set; }

    public static SourceConnection ForPlaylistUrl(string? name, string? url, bool allowPrivateNetwork = false)
    {
        var validName = RequireName(name);
        var uri = RequireHttpUrl(url, "Playlist URL");
        return new SourceConnection(validName, SourceKind.M3uUrl, url!.Trim(), Endpoint(uri)) { AllowPrivateNetwork = allowPrivateNetwork };
    }

    public static SourceConnection ForPlaylistFile(string? name, string? path)
    {
        var validName = RequireName(name);
        var trimmed = path?.Trim() ?? string.Empty;
        if (trimmed.Length == 0 || !Path.IsPathFullyQualified(trimmed) || Path.GetFileName(trimmed).Length == 0)
        {
            throw new SourceValidationException("Playlist file must be a full path to a file.");
        }

        return new SourceConnection(validName, SourceKind.M3uFile, trimmed, Path.GetFileName(trimmed));
    }

    public static SourceConnection ForXtream(
        string? name,
        string? serverUrl,
        string? username,
        string? password,
        bool includeVod = true,
        bool includeSeries = true,
        bool allowPrivateNetwork = false)
    {
        var validName = RequireName(name);
        var uri = RequireHttpUrl(serverUrl, "Server URL");
        if (uri.Query.Length > 0 || uri.Fragment.Length > 0 || uri.UserInfo.Length > 0)
        {
            throw new SourceValidationException("Server URL must not contain a query, fragment, or user name.");
        }

        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
        {
            throw new SourceValidationException("User name and password are required.");
        }

        var baseUrl = serverUrl!.Trim().TrimEnd('/');
        return new SourceConnection(validName, SourceKind.Xtream, baseUrl, Endpoint(uri))
        {
            Xtream = new XtreamCredentials(baseUrl, username.Trim(), password),
            IncludeVod = includeVod,
            IncludeSeries = includeSeries,
            AllowPrivateNetwork = allowPrivateNetwork,
        };
    }

    /// <summary>A copy that uses this guide. Give a URL, a file, or neither (which changes nothing).</summary>
    public SourceConnection WithGuide(string? url, string? file)
    {
        var hasUrl = !string.IsNullOrWhiteSpace(url);
        var hasFile = !string.IsNullOrWhiteSpace(file);
        if (hasUrl && hasFile)
        {
            throw new SourceValidationException("Give a guide URL or a guide file, not both.");
        }

        if (!hasUrl && !hasFile)
        {
            return this;
        }

        if (hasUrl)
        {
            RequireHttpUrl(url, "Guide URL");
        }
        else if (!Path.IsPathFullyQualified(file!.Trim()) || Path.GetFileName(file.Trim()).Length == 0)
        {
            throw new SourceValidationException("Guide file must be a full path to a file.");
        }

        var copy = (SourceConnection)MemberwiseClone();
        copy.GuideLocation = (hasUrl ? url : file)!.Trim();
        copy.GuideIsFile = hasFile;
        return copy;
    }

    public override string ToString() => $"SourceConnection {{ Kind = {Kind}, DisplayLocation = {DisplayLocation} }}";

    private static string RequireName(string? name)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        return trimmed.Length is 0 or > MaxNameLength
            ? throw new SourceValidationException($"Name must be 1 to {MaxNameLength} characters.")
            : trimmed;
    }

    private static Uri RequireHttpUrl(string? value, string label) =>
        Uri.TryCreate(value?.Trim(), UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            ? uri
            : throw new SourceValidationException($"{label} must be a full http or https address.");

    private static string Endpoint(Uri uri) => uri.GetComponents(UriComponents.SchemeAndServer, UriFormat.UriEscaped);
}
