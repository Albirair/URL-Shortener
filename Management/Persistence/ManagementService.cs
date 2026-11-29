using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;

namespace URLShortener.Management.Persistence;

/// <summary>Owns URL changes and their transactional integration-event records.</summary>
public sealed class ManagementService(ManagementDbContext db, TimeProvider timeProvider)
{
    public async Task<(UrlRecord? Url, bool Conflict)> CreateAsync(
        string ownerId,
        string originalUrl,
        string idempotencyKey,
        CancellationToken cancellationToken)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(originalUrl)));
        var existing = await db.IdempotencyRequests.AsNoTracking()
            .SingleOrDefaultAsync(item => item.OwnerId == ownerId && item.Key == idempotencyKey, cancellationToken);
        if (existing is not null)
        {
            return existing.RequestHash == hash
                ? (await db.Urls.AsNoTracking().SingleOrDefaultAsync(url => url.Id == existing.UrlId, cancellationToken), false)
                : (null, true);
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var createdUtc = timeProvider.GetUtcNow();
        var url = new UrlRecord(originalUrl, ownerId, createdUtc);
        db.Urls.Add(url);
        await db.SaveChangesAsync(cancellationToken);
        db.CreatedOutbox.Add(new CreatedOutboxRecord(url.Id, url.OriginalUrl, createdUtc));
        db.IdempotencyRequests.Add(new IdempotencyRecord(ownerId, idempotencyKey, hash, url.Id, createdUtc));

        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return (url, false);
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(cancellationToken);
            db.ChangeTracker.Clear();
            var concurrent = await db.IdempotencyRequests.AsNoTracking()
                .SingleOrDefaultAsync(item => item.OwnerId == ownerId && item.Key == idempotencyKey, cancellationToken);
            if (concurrent is null)
            {
                throw;
            }

            return concurrent.RequestHash == hash
                ? (await db.Urls.AsNoTracking().SingleOrDefaultAsync(item => item.Id == concurrent.UrlId, cancellationToken), false)
                : (null, true);
        }
    }

    public async Task<bool> DeleteAsync(string ownerId, long id, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var url = await db.Urls.SingleOrDefaultAsync(item => item.Id == id && item.OwnerId == ownerId, cancellationToken);
        if (url is null)
        {
            return false;
        }

        db.DeletedOutbox.Add(new DeletedOutboxRecord(url.Id, timeProvider.GetUtcNow()));
        db.Urls.Remove(url);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public Task<List<UrlRecord>> ListAsync(string ownerId, CancellationToken cancellationToken) =>
        db.Urls.AsNoTracking().Where(url => url.OwnerId == ownerId)
            .OrderByDescending(url => url.CreatedUtc).ToListAsync(cancellationToken);

    public Task<UrlRecord?> FindAsync(string ownerId, long id, CancellationToken cancellationToken) =>
        db.Urls.AsNoTracking().SingleOrDefaultAsync(url => url.Id == id && url.OwnerId == ownerId, cancellationToken);

}
