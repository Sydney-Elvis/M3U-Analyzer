using M3UAnalyzer.Ingestion.Fetching;

namespace M3UAnalyzer.Application.Tests.TestSupport;

/// <summary>Stands in for the internet: answers with files from tests/Fixtures and remembers every request.</summary>
public sealed class FakeProvider(string tempDirectory) : ISourceFetcher
{
    public List<(string Url, FetchPolicy Policy)> Requests { get; } = [];

    public Exception? Failure { get; set; }

    public Dictionary<string, string> Overrides { get; } = new(StringComparer.Ordinal);

    /// <summary>Runs before each answer; lets a test pause or cancel an import.</summary>
    public Func<CancellationToken, Task>? BeforeAnswer { get; set; }

    public async Task<FetchedContent> FetchUrlAsync(string url, FetchPolicy policy, CancellationToken cancellationToken)
    {
        lock (Requests)
        {
            Requests.Add((url, policy));
        }

        if (BeforeAnswer is { } wait)
        {
            await wait(cancellationToken);
        }

        if (Failure is not null)
        {
            throw Failure;
        }

        var name = FixtureFor(url);
        var text = Overrides.TryGetValue(name, out var replacement)
            ? replacement
            : await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", name), cancellationToken);
        var path = Path.Combine(tempDirectory, Guid.NewGuid().ToString("N"));
        await File.WriteAllTextAsync(path, text, cancellationToken);
        return new FetchedContent(path, new FileInfo(path).Length, null, false);
    }

    private static string FixtureFor(string url)
    {
        if (url.Contains("xmltv", StringComparison.Ordinal))
        {
            return "xmltv/guide-small.xml";
        }

        if (!url.Contains("player_api.php", StringComparison.Ordinal))
        {
            return "m3u/defects-small.m3u";
        }

        const string marker = "action=get_";
        var start = url.IndexOf(marker, StringComparison.Ordinal);
        return start < 0 ? "xtream/account_info.json" : $"xtream/{url[(start + marker.Length)..].Split('&')[0]}.json";
    }
}
