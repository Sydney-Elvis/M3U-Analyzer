using System.Globalization;
using M3UAnalyzer.Domain.Sources;
using M3UAnalyzer.Ingestion.Epg;
using M3UAnalyzer.Ingestion.Fetching;
using M3Undle.Core.Providers;

namespace M3UAnalyzer.Application.Guides;

/// <param name="Bytes">Size after unpacking.</param>
public sealed record GuideDownload(GuideContent Guide, long Bytes);

/// <summary>Downloads and reads the guide of one source. The address is used here and goes nowhere else.</summary>
public sealed class GuideReader(ISourceFetcher fetcher)
{
    /// <summary>After unpacking. A guide is read piece by piece, so this protects the disk rather than the memory.</summary>
    public const long MaxBytes = 2L * 1024 * 1024 * 1024;

    private static readonly TimeSpan MaxDuration = TimeSpan.FromMinutes(30);

    /// <summary>Returns null when the source has no guide. Failures are <see cref="FetchFailedException"/> with a message that is safe to show.</summary>
    public async Task<GuideDownload?> ReadAsync(SourceConnection connection, CancellationToken cancellationToken, IProgress<string>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(connection);

        if (connection is { GuideIsFile: true, GuideLocation: { } path })
        {
            return await ReadFileAsync(path, progress, cancellationToken);
        }

        if ((connection.GuideLocation ?? ProviderGuide(connection.Xtream)) is not { } url)
        {
            return null;
        }

        progress?.Report("Downloading guide");
        var policy = FetchPolicy.Default with { AllowPrivateNetworks = connection.AllowPrivateNetwork, MaxBytes = MaxBytes, HardTimeout = MaxDuration };
        FetchedContent content;
        try
        {
            content = await fetcher.FetchUrlAsync(url, policy, cancellationToken);
        }
        catch (FetchFailedException exception) when (exception.Kind == FetchFailureKind.TooLarge)
        {
            throw TooLarge();
        }

        using (content)
        {
            return await ParseAsync(content.TempFilePath, content.Bytes, progress, cancellationToken);
        }
    }

    private static string? ProviderGuide(XtreamCredentials? login) =>
        login is null ? null : XtreamProviderUrls.BuildXmltvUrl(login.BaseUrl, login.Username, login.Password);

    private static async Task<GuideDownload> ReadFileAsync(string path, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        var file = new FileInfo(path);
        if (!file.Exists)
        {
            throw new FetchFailedException(FetchFailureKind.FileNotFound, "The guide file was not found.");
        }

        return file.Length > MaxBytes ? throw TooLarge() : await ParseAsync(path, file.Length, progress, cancellationToken);
    }

    private static async Task<GuideDownload> ParseAsync(string path, long bytes, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        progress?.Report("Reading guide");
        var count = progress is null ? null : new Counter(progress);
        var guide = await Task.Run(
            () =>
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.SequentialScan);
                return GuideStreamReader.Read(stream, count, cancellationToken);
            },
            cancellationToken);
        return guide.Channels.Count == 0
            ? throw new FetchFailedException(FetchFailureKind.Network, "The guide contained no channels or programmes.")
            : new GuideDownload(guide, bytes);
    }

    private static FetchFailedException TooLarge() => new(FetchFailureKind.TooLarge, "The guide is larger than 2 GB.");

    /// <summary>Passes the count on every 100,000 programmes.</summary>
    private sealed class Counter(IProgress<string> progress) : IProgress<int>
    {
        private int _next = 100_000;

        public void Report(int value)
        {
            if (value >= _next)
            {
                _next = value + 100_000;
                progress.Report($"Reading guide, {value.ToString("N0", CultureInfo.InvariantCulture)} programmes so far");
            }
        }
    }
}
