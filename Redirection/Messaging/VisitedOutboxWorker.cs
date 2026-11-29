using System.Text.Json;
using Confluent.Kafka;
using Microsoft.EntityFrameworkCore;
using URLShortener.Contracts;
using URLShortener.Redirection.Persistence;

namespace URLShortener.Redirection.Messaging;

internal sealed class VisitedOutboxWorker(IServiceScopeFactory scopeFactory, IProducer<Null, string> producer,
    IConfiguration configuration, ILogger<VisitedOutboxWorker> logger, TimeProvider timeProvider) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromSeconds(Math.Max(1, configuration.GetValue("Messaging:PollIntervalSeconds", 5)));
        var topic = configuration["Messaging:VisitedTopic"] ?? "urls-visited";
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<RedirectionDbContext>();
                var rows = await db.VisitedOutbox.Where(item => item.PublishedUtc == null)
                    .OrderBy(item => item.VisitedUtc).Take(100).ToListAsync(stoppingToken);
                foreach (var row in rows)
                {
                    if (!ShortCodeCodec.TryDecode(row.ShortCode, out var id))
                    {
                        throw new InvalidDataException($"The stored short code '{row.ShortCode}' cannot be decoded.");
                    }

                    var integrationEvent = new UrlVisitedEvent(row.EventId, id, row.VisitedUtc);
                    await producer.ProduceAsync(topic, new Message<Null, string>
                    {
                        Value = JsonSerializer.Serialize(integrationEvent)
                    }, stoppingToken);
                    row.MarkPublished(timeProvider.GetUtcNow());
                }

                await db.SaveChangesAsync(stoppingToken);
                if (rows.Count > 0)
                {
                    logger.LogInformation("Published {Count} visit events.", rows.Count);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Publishing visited events failed; the worker will retry.");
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
