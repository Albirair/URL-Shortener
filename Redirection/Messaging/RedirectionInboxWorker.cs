using System.Text.Json;
using Confluent.Kafka;
using Microsoft.EntityFrameworkCore;
using URLShortener.Contracts;
using URLShortener.Redirection.Persistence;
namespace URLShortener.Redirection.Messaging;

internal sealed class RedirectionInboxWorker(IServiceScopeFactory scopeFactory, IConfiguration configuration,
    ILogger<RedirectionInboxWorker> logger, TimeProvider timeProvider) : BackgroundService
{
    private const int MaxBatchSize = 100;
    private const int BatchTimeOut = 10;
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var consumerConfig = new ConsumerConfig
        {
            BootstrapServers = configuration["Kafka:BootstrapServers"] ?? configuration.GetConnectionString("kafka") ?? "localhost:9092",
            GroupId = configuration["Messaging:RedirectionConsumerGroup"] ?? "redirection-events-v1",
            EnableAutoOffsetStore = false,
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
                    var messages = new List<ConsumeResult<Ignore, string>>(MaxBatchSize)
                    {
                        consumer.Consume(stoppingToken)
                    };
                    while (messages.Count < MaxBatchSize)
                    {
                        var message = consumer.Consume(BatchTimeOut);
                        if (message is null)
                        {
                            break;
                        }
                        messages.Add(message);
                    }
                    await using var scope = scopeFactory.CreateAsyncScope();
                    var db = scope.ServiceProvider.GetRequiredService<RedirectionDbContext>();
                    var createdEvents = new List<UrlCreatedEvent>();
                    var deletedEvents = new List<UrlDeletedEvent>();
                    foreach (var message in messages)
                    {
                        if (message.Topic == createdTopic)
                        {
                            createdEvents.Add(JsonSerializer.Deserialize<UrlCreatedEvent>(message.Message.Value)
                                ?? throw new InvalidDataException("A created event could not be deserialized."));
                        }
                        else if (message.Topic == deletedTopic)
                        {
                            deletedEvents.Add(JsonSerializer.Deserialize<UrlDeletedEvent>(message.Message.Value)
                                ?? throw new InvalidDataException("A deleted event could not be deserialized."));
                        }
                    }
                    if (createdEvents.Count > 0)
                    {
                        var createdIds = createdEvents.Select(integrationEvent => integrationEvent.UrlId).Distinct().ToArray();
                        var existingCreatedIds = (await db.CreatedInbox
                            .Where(item => createdIds.Contains(item.UrlId))
                            .Select(item => item.UrlId)
                            .ToListAsync(stoppingToken)).ToHashSet();
                        var createdRecords = createdEvents
                            .Where(integrationEvent => existingCreatedIds.Add(integrationEvent.UrlId))
                            .Select(integrationEvent => new CreatedInboxRecord(
                                integrationEvent.UrlId, integrationEvent.OriginalUrl, timeProvider.GetUtcNow()))
                            .ToArray();
                        db.CreatedInbox.AddRange(createdRecords);
                        await db.SaveChangesAsync(stoppingToken);
                    }
                    if (deletedEvents.Count > 0)
                    {
                        var deletedIds = deletedEvents.Select(integrationEvent => integrationEvent.UrlId).Distinct().ToArray();
                        var existingDeletedIds = (await db.DeletedInbox
                            .Where(item => deletedIds.Contains(item.UrlId))
                            .Select(item => item.UrlId)
                            .ToListAsync(stoppingToken)).ToHashSet();
                        var deletedRecords = deletedEvents
                            .Where(integrationEvent => existingDeletedIds.Add(integrationEvent.UrlId))
                            .Select(integrationEvent => new DeletedInboxRecord(integrationEvent.UrlId, timeProvider.GetUtcNow()))
                            .ToArray();
                        db.DeletedInbox.AddRange(deletedRecords);
                        await db.SaveChangesAsync(stoppingToken);
                    }
                    foreach (var message in messages)
                    {
                        consumer.StoreOffset(message);
                    }
                }
                consumer.Close();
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
}