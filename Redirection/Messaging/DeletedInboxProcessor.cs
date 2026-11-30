using URLShortener.Redirection.Persistence;
using Microsoft.EntityFrameworkCore;
using URLShortener.Contracts;
using Microsoft.Extensions.Caching.Distributed;
namespace URLShortener.Redirection.Messaging;

internal sealed class DeletedInboxProcessor(IServiceScopeFactory scopeFactory, IDistributedCache cache, IConfiguration configuration,
    ILogger<DeletedInboxProcessor> logger, TimeProvider timeProvider) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromSeconds(configuration.GetValue("Messaging:PollIntervalSeconds", 5));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<RedirectionDbContext>();
                await using var transaction = await db.Database.BeginTransactionAsync(stoppingToken);
                var batch = await db.DeletedInbox.Where(item => item.ProcessedUtc == null)
                    .OrderBy(item => item.ReceivedUtc).Take(100).ToListAsync(stoppingToken);
                var toBeDeleted = batch.Select(item => ShortCodeCodec.Encode(item.UrlId));
                await db.Mappings.Join(toBeDeleted, mapping => mapping.ShortCode,
                deleted => deleted, (mapping, _) => mapping).ExecuteDeleteAsync(stoppingToken);
                batch.ForEach(item => item.MarkProcessed(timeProvider.GetUtcNow()));
                await db.SaveChangesAsync(stoppingToken);
                await transaction.CommitAsync(stoppingToken);
                foreach (string shortCode in toBeDeleted)
                {
                    await cache.RemoveAsync($"mapping:{shortCode}", stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Processing the visited-event inbox failed; the worker will retry.");
            }
            try
            {
                await Task.Delay(interval, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }
}