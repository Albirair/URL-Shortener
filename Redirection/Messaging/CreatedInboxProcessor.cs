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
                await using var transaction = await db.Database.BeginTransactionAsync(stoppingToken);
                var batch = await db.CreatedInbox.Where(item => item.ProcessedUtc == null)
                .LeftJoin(db.DeletedInbox, created => created.UrlId,
                deleted => deleted.UrlId, (Created, Deleted) =>
                new { Created, DeletedId = Deleted != null ? Deleted.UrlId : (long?)null })
                    .OrderBy(item => item.Created.ReceivedUtc).Take(100).ToListAsync(stoppingToken);
                var toBeInserted = batch.Where(item => item.DeletedId is null)
                .Select(item => new ShortUrlMapping(ShortCodeCodec.Encode(item.Created.UrlId), item.Created.OriginalUrl));
                await db.Mappings.AddRangeAsync(toBeInserted, stoppingToken);
                batch.ForEach(item => item.Created.MarkProcessed(timeProvider.GetUtcNow()));
                await db.SaveChangesAsync(stoppingToken);
                await transaction.CommitAsync(stoppingToken);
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