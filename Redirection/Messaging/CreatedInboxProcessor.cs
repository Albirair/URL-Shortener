using URLShortener.Redirection.Persistence;
using Microsoft.EntityFrameworkCore;
using URLShortener.Contracts;
namespace URLShortener.Redirection.Messaging;

internal sealed class CreatedInboxProcessor(IServiceScopeFactory scopeFactory, IConfiguration configuration,
    ILogger<CreatedInboxProcessor> logger, TimeProvider timeProvider) : BackgroundService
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
                var batch = await db.CreatedInbox.Where(item => item.ProcessedUtc == null)
                    .OrderBy(item => item.ReceivedUtc).Take(100).ToListAsync(stoppingToken);
                if (batch.Count > 0)
                {
                    await using var transaction = await db.Database.BeginTransactionAsync(stoppingToken);
                    foreach (var createdRecord in batch)
                    {
                        bool wasDeleted = await db.DeletedInbox.AnyAsync(deletedRecord => deletedRecord.UrlId == createdRecord.UrlId, stoppingToken);
                        if (!wasDeleted)
                        {
                            string encodedUrlId = ShortCodeCodec.Encode(createdRecord.UrlId);
                            ShortUrlMapping? existing = await db.Mappings.SingleOrDefaultAsync(item => item.ShortCode == encodedUrlId, stoppingToken);
                            if (existing is null)
                            {
                                db.Mappings.Add(new ShortUrlMapping(encodedUrlId, createdRecord.OriginalUrl));
                            }
                        }
                        createdRecord.MarkProcessed(timeProvider.GetUtcNow());
                    }
                    await db.SaveChangesAsync(stoppingToken);
                    await transaction.CommitAsync(stoppingToken);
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