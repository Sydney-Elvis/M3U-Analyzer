using M3UAnalyzer.Data.Entities;
using M3UAnalyzer.Data.Snapshots;
using M3UAnalyzer.Domain.Sources;
using Microsoft.EntityFrameworkCore;

namespace M3UAnalyzer.Data.Sources;

public sealed class SourceRepository(IDbContextFactory<AnalyzerDbContext> contextFactory, TimeProvider timeProvider)
{
    private const int MaxDisplayLocationLength = 500;

    public async Task<string> SaveAsync(SourceConnection connection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(connection);

        await using var db = contextFactory.CreateDbContext();
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var source = await db.Sources.SingleOrDefaultAsync(item => item.Name == connection.Name, cancellationToken);
        if (source is null)
        {
            source = new SourceEntity
            {
                Id = Guid.NewGuid().ToString("D"),
                Name = connection.Name,
                CreatedUtc = now,
            };
            db.Sources.Add(source);
        }

        source.Kind = connection.Kind;
        source.DisplayLocation = connection.DisplayLocation.Length > MaxDisplayLocationLength
            ? connection.DisplayLocation[..MaxDisplayLocationLength]
            : connection.DisplayLocation;
        source.IncludeVod = connection.IncludeVod;
        source.IncludeSeries = connection.IncludeSeries;
        source.UpdatedUtc = now;
        await db.SaveChangesAsync(cancellationToken);
        return source.Id;
    }

    public async Task<IReadOnlyList<SourceSummary>> ListAsync(CancellationToken cancellationToken)
    {
        await using var db = contextFactory.CreateDbContext();
        return await db.Sources
            .AsNoTracking()
            .OrderBy(source => source.Name)
            .Select(source => new SourceSummary(
                source.Id,
                source.Name,
                source.Kind,
                source.DisplayLocation,
                source.CreatedUtc,
                source.CurrentSnapshotId))
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> DeleteAsync(string id, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);

        await using var db = contextFactory.CreateDbContext();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var source = await db.Sources.SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (source is null)
        {
            return false;
        }

        var snapshotIds = await db.Snapshots
            .Where(snapshot => snapshot.SourceId == id)
            .Select(snapshot => snapshot.Id)
            .ToListAsync(cancellationToken);
        foreach (var snapshotId in snapshotIds)
        {
            await SnapshotService.DeleteCatalogRowsAsync(db, snapshotId, cancellationToken);
        }

        db.Sources.Remove(source);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }
}
