using System.Diagnostics;
using M3UAnalyzer.Analysis.Guides;
using M3UAnalyzer.Analysis.Presentation;
using M3UAnalyzer.Data.Catalog;
using M3UAnalyzer.Data.Snapshots;
using M3UAnalyzer.Domain.Epg;
using M3UAnalyzer.Domain.Imports;
using M3UAnalyzer.Domain.Security;
using M3UAnalyzer.Domain.Sources;
using M3UAnalyzer.Ingestion.Fetching;

namespace M3UAnalyzer.Application.Guides;

/// <param name="Message">Safe to show.</param>
/// <param name="Figures">Text for passing on, without addresses or logins. Null when no guide was read.</param>
public sealed record GuideImportResult(SectionStatus Status, string Message, string? Figures = null);

/// <summary>Fetches the guide of a catalog that is already stored. Whatever happens here, the catalog stays as it is.</summary>
public sealed class GuideImporter(GuideReader reader, GuideQueries queries, GuideWriter writer, SnapshotService snapshots, TimeProvider time)
{
    public async Task<GuideImportResult> ImportAsync(string snapshotId, SourceConnection connection, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(snapshotId);
        ArgumentNullException.ThrowIfNull(connection);

        try
        {
            var timer = Stopwatch.StartNew();
            var read = time.GetUtcNow().UtcDateTime;
            if (await reader.ReadAsync(connection, cancellationToken, progress) is not { } download)
            {
                await snapshots.SetGuideResultAsync(snapshotId, SectionStatus.NotRequested, 0, null, CancellationToken.None);
                return new GuideImportResult(SectionStatus.NotRequested, "no guide address given");
            }

            progress?.Report("Saving guide");
            var guide = download.Guide;
            var items = await queries.GetCandidatesAsync(snapshotId, cancellationToken);
            var links = GuideLinker.Link(GuideFigures.Summaries(guide), items);
            await writer.WriteAsync(
                snapshotId,
                new GuideFacts(read, download.Bytes, guide.Stats, guide.UnusableProgrammes, TitleFingerprint.Version),
                guide.Channels,
                links,
                cancellationToken);
            await snapshots.SetGuideResultAsync(snapshotId, SectionStatus.Ok, guide.Channels.Count, null, CancellationToken.None);

            var figures = GuideFigures.Build(guide, items, links);
            return new GuideImportResult(
                SectionStatus.Ok,
                $"guide with {DisplayFormatter.Count(guide.Channels.Count)} channels",
                figures.ToText(connection.Name, download.Bytes, timer.Elapsed));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return await FailAsync(snapshotId, "Cancelled.");
        }
        catch (FetchFailedException exception)
        {
            return await FailAsync(snapshotId, TextRedactor.Redact(exception.Message)!);
        }
        catch (Exception exception)
        {
            return await FailAsync(snapshotId, $"Unexpected error ({exception.GetType().Name}).");
        }
    }

    private async Task<GuideImportResult> FailAsync(string snapshotId, string error)
    {
        await snapshots.SetGuideResultAsync(snapshotId, SectionStatus.Failed, 0, error, CancellationToken.None);
        return new GuideImportResult(SectionStatus.Failed, $"guide failed: {error}");
    }
}
