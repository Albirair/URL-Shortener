using System.Text.Json;
using Confluent.Kafka;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using URLShortener.Contracts;
using URLShortener.Redirection.Persistence;

namespace URLShortener.Redirection.Messaging;

internal sealed class RedirectionInboxWorker(IServiceScopeFactory scopeFactory, IDistributedCache cache, IConfiguration configuration,
    ILogger<RedirectionInboxWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var consumerConfig = new ConsumerConfig
        {
            BootstrapServers = configuration["Kafka:BootstrapServers"] ?? configuration.GetConnectionString("kafka") ?? "localhost:9092",
            GroupId = configuration["Messaging:RedirectionConsumerGroup"] ?? "redirection-events-v1",
            AutoOffsetReset = AutoOffsetReset.Earliest,
            EnableAutoCommit = false,
            EnableAutoOffsetStore = false
        };
        var createdTopic = configuration["Messaging:CreatedTopic"] ?? "urls-created";
        var deletedTopic = configuration["Messaging:DeletedTopic"] ?? "urls-deleted";

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var consumer = new ConsumerBuilder<Ignore, string>(consumerConfig).Build();
                consumer.Subscribe([createdTopic, deletedTopic]);
                while (!stoppingToken.IsCancellationRequested)
                {
                    var message = consumer.Consume(stoppingToken);
                    await using var scope = scopeFactory.CreateAsyncScope();
                    var db = scope.ServiceProvider.GetRequiredService<RedirectionDbContext>();
                    if (message.Topic == createdTopic)
                    {
                        await ApplyCreatedAsync(db, message.Message.Value, stoppingToken);
                    }
                    else if (message.Topic == deletedTopic)
                    {
                        var integrationEvent = JsonSerializer.Deserialize<UrlDeletedEvent>(message.Message.Value)
                            ?? throw new InvalidDataException("A deleted event could not be deserialized.");
                        await ApplyDeletedAsync(db, integrationEvent, stoppingToken);
                        var code = ShortCodeCodec.Encode(integrationEvent.Id);
                        await cache.RemoveAsync($"mapping:{code}", stoppingToken);
                    }

                    consumer.Commit(message);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Consuming URL integration events failed; the worker will reconnect.");
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(Math.Max(1, configuration.GetValue("Messaging:RetryDelaySeconds", 5))), stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
            }
        }
    }

    private static async Task ApplyCreatedAsync(RedirectionDbContext db, string payload, CancellationToken cancellationToken)
    {
        var integrationEvent = JsonSerializer.Deserialize<UrlCreatedEvent>(payload)
            ?? throw new InvalidDataException("A created event could not be deserialized.");
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (await db.CreatedInbox.AnyAsync(item => item.EventId == integrationEvent.EventId, cancellationToken))
        {
            await transaction.CommitAsync(cancellationToken);
            return;
        }

        db.CreatedInbox.Add(new CreatedInboxRecord(integrationEvent.EventId, integrationEvent.Id));
        var wasDeleted = await db.DeletedInbox.AnyAsync(item => item.UrlId == integrationEvent.Id, cancellationToken);
        if (!wasDeleted)
        {
            var existing = await db.Mappings.SingleOrDefaultAsync(item => item.UrlId == integrationEvent.Id, cancellationToken);
            if (existing is null)
            {
                db.Mappings.Add(new ShortUrlMapping(
                    integrationEvent.Id, ShortCodeCodec.Encode(integrationEvent.Id), integrationEvent.OriginalUrl));
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private static async Task ApplyDeletedAsync(RedirectionDbContext db, UrlDeletedEvent integrationEvent, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (!await db.DeletedInbox.AnyAsync(item => item.EventId == integrationEvent.EventId, cancellationToken))
        {
            db.DeletedInbox.Add(new DeletedInboxRecord(integrationEvent.EventId, integrationEvent.Id));
        }

        var mapping = await db.Mappings.SingleOrDefaultAsync(item => item.UrlId == integrationEvent.Id, cancellationToken);
        if (mapping is not null)
        {
            db.Mappings.Remove(mapping);
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
