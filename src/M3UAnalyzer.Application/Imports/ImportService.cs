using System.Reflection;
using M3UAnalyzer.Application.Catalog;
using M3UAnalyzer.Application.Guides;
using M3UAnalyzer.Data;
using M3UAnalyzer.Data.Snapshots;
using M3UAnalyzer.Domain.Imports;
using M3UAnalyzer.Domain.Sources;
using M3UAnalyzer.Ingestion.Fetching;
using M3UAnalyzer.Ingestion.M3u;
using M3UAnalyzer.Ingestion.Xtream;

namespace M3UAnalyzer.Application.Imports;

/// <summary>Result of one import. <see cref="Error"/> is safe to show.</summary>
/// <param name="Guide">Null when there was no catalog to fetch a guide for. A failed guide never fails the import.</param>
public sealed record ImportResult(string SnapshotId, SnapshotStatus Status, string? Error, GuideImportResult? Guide = null);

public sealed class ImportService(AppPaths paths, SnapshotService snapshots, ISourceFetcher fetcher, M3uImporter playlistImporter, XtreamImporter xtreamImporter, CatalogIndexer indexer, GuideImporter guides)
{
    private const string CoreReferenceKey = "M3UndleCoreRef";

    private readonly SemaphoreSlim _gate = new(1, 1);

    public const long MaxPlaylistBytes = 64L * 1024 * 1024;
    public const int RulesVersion = 1;
    public const int SnapshotsToKeep = 3;

    public async Task<ImportResult> ImportAsync(string sourceId, SourceConnection connection, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceId);
        ArgumentNullException.ThrowIfNull(connection);

        await _gate.WaitAsync(cancellationToken);
        try
        {
            var coreReference = typeof(ImportService).Assembly
                .GetCustomAttributes<AssemblyMetadataAttribute>()
                .FirstOrDefault(attribute => attribute.Key == CoreReferenceKey)?.Value;
            var snapshotId = await snapshots.BeginAsync(sourceId, coreReference, RulesVersion, cancellationToken);

            var finish = await RunImportAsync(snapshotId, connection, progress, cancellationToken);
            // An empty answer is usually an expired account or an error page. Failing keeps the last good catalog.
            if (finish is { Cancelled: false, FatalError: null } && !await snapshots.HasItemsAsync(snapshotId, CancellationToken.None))
            {
                finish = finish with { FatalError = "The source returned no channels, movies or series." };
            }

            var status = await snapshots.FinishAsync(snapshotId, finish, CancellationToken.None);
            await snapshots.ApplyRetentionAsync(sourceId, SnapshotsToKeep, CancellationToken.None);
            GuideImportResult? guide = null;
            if (status is SnapshotStatus.Complete or SnapshotStatus.Partial)
            {
                await indexer.EnsureAsync(snapshotId, progress, CancellationToken.None);
                // The catalog is stored and usable by now, so a slow, failed or cancelled guide costs nothing.
                guide = await guides.ImportAsync(snapshotId, connection, progress, cancellationToken);
            }

            var error = status switch
            {
                SnapshotStatus.Cancelled => "Import cancelled.",
                SnapshotStatus.Failed => finish.FatalError ?? "Nothing could be imported from this source.",
                _ => null,
            };
            return new ImportResult(snapshotId, status, error, guide);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Fetches only the guide again, for a catalog that is already stored.</summary>
    public async Task<GuideImportResult> ImportGuideAsync(string snapshotId, SourceConnection connection, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            return await guides.ImportAsync(snapshotId, connection, progress, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<SnapshotFinish> RunImportAsync(string snapshotId, SourceConnection connection, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        try
        {
            var writer = new SnapshotWriter(AnalyzerDatabase.CreateConnectionString(paths.DatabaseFile), snapshotId);
            var policy = FetchPolicy.Default with { AllowPrivateNetworks = connection.AllowPrivateNetwork };

            return connection.Kind switch
            {
                SourceKind.M3uUrl => await ImportPlaylistUrlAsync(connection.Location, writer, policy, progress, cancellationToken),
                SourceKind.M3uFile => await ImportPlaylistFileAsync(connection.Location, writer, progress, cancellationToken),
                SourceKind.Xtream => await ImportXtreamAsync(connection, writer, policy, progress, cancellationToken),
                _ => throw new ArgumentOutOfRangeException(nameof(connection), connection.Kind, null),
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return new SnapshotFinish(Cancelled: true);
        }
        catch (Exception exception) when (exception is FetchFailedException or XtreamAuthenticationException)
        {
            return new SnapshotFinish(FatalError: exception.Message);
        }
        catch (Exception exception)
        {
            return new SnapshotFinish(FatalError: $"Unexpected error ({exception.GetType().Name}).");
        }
    }

    private async Task<SnapshotFinish> ImportPlaylistUrlAsync(string location, SnapshotWriter writer, FetchPolicy policy, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        progress?.Report("Downloading playlist");
        string playlist;
        long bytes;
        using (var content = await fetcher.FetchUrlAsync(location, policy with { MaxBytes = MaxPlaylistBytes }, cancellationToken))
        {
            bytes = content.Bytes;
            playlist = await content.ReadAllTextAsync(cancellationToken);
        }

        progress?.Report("Reading playlist");
        await playlistImporter.ImportAsync(playlist, writer, cancellationToken);
        return new SnapshotFinish(BytesFetched: bytes);
    }

    private async Task<SnapshotFinish> ImportPlaylistFileAsync(string location, SnapshotWriter writer, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        progress?.Report("Reading playlist");
        var file = new FileInfo(location);
        if (!file.Exists)
        {
            return new SnapshotFinish(FatalError: "The playlist file was not found.");
        }

        if (file.Length > MaxPlaylistBytes)
        {
            return new SnapshotFinish(FatalError: "The playlist file is larger than 64 MB.");
        }

        var playlist = await File.ReadAllTextAsync(location, cancellationToken);
        await playlistImporter.ImportAsync(playlist, writer, cancellationToken);
        return new SnapshotFinish(BytesFetched: file.Length);
    }

    private async Task<SnapshotFinish> ImportXtreamAsync(SourceConnection connection, SnapshotWriter writer, FetchPolicy policy, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        progress?.Report("Downloading catalog");
        var credentials = connection.Xtream
            ?? throw new InvalidOperationException("The Xtream source is missing its credentials.");
        var summary = await xtreamImporter.ImportAsync(
            credentials,
            new XtreamImportOptions(connection.IncludeVod, connection.IncludeSeries),
            policy,
            writer,
            cancellationToken);
        var account = summary.Account is { } reported
            ? new SnapshotAccount(reported.Status, reported.ExpiresUtc?.UtcDateTime, reported.MaxConnections)
            : null;
        return new SnapshotFinish(Account: account);
    }
}
