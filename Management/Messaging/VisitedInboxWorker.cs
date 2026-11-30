using System.Text.Json;
using Confluent.Kafka;
using Microsoft.EntityFrameworkCore;
using URLShortener.Contracts;
using URLShortener.Management.Persistence;
namespace URLShortener.Management.Messaging;

internal sealed class VisitedInboxWorker(IServiceScopeFactory scopeFactory, IConfiguration configuration,
    ILogger<VisitedInboxWorker> logger, TimeProvider timeProvider) : BackgroundService
{
    private const int MaxBatchSize = 100;
    private const int BatchTimeOut = 10;
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var options = new ConsumerConfig
        {
            BootstrapServers = configuration["Kafka:BootstrapServers"] ?? configuration.GetConnectionString("kafka") ?? "localhost:9092",
            GroupId = configuration["Messaging:VisitedConsumerGroup"] ?? "management-visited-v1",
            EnableAutoOffsetStore = false
        };
        var topic = configuration["Messaging:VisitedTopic"] ?? "urls-visited";
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var consumer = new ConsumerBuilder<Ignore, string>(options).Build();
                consumer.Subscribe(topic);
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
                    var integrationEvents = messages
                        .Select(message => JsonSerializer.Deserialize<UrlVisitedEvent>(message.Message.Value)
                            ?? throw new InvalidDataException("A visited event could not be deserialized."))
                        .DistinctBy(integrationEvent => integrationEvent.EventId)
                        .ToArray();
                    await using var scope = scopeFactory.CreateAsyncScope();
                    var db = scope.ServiceProvider.GetRequiredService<ManagementDbContext>();
                    var eventIds = integrationEvents.Select(integrationEvent => integrationEvent.EventId).ToArray();
                    var existingEventIds = (await db.VisitedInbox
                        .Where(item => eventIds.Contains(item.EventId))
                        .Select(item => item.EventId)
                        .ToListAsync(stoppingToken)).ToHashSet();
                    var visitedRecords = integrationEvents
                        .Where(integrationEvent => existingEventIds.Add(integrationEvent.EventId))
                        .Select(integrationEvent => new VisitedInboxRecord(
                            integrationEvent.EventId, integrationEvent.Id, integrationEvent.VisitedUtc, timeProvider.GetUtcNow()))
                        .ToArray();
                    db.VisitedInbox.AddRange(visitedRecords);
                    if (visitedRecords.Length > 0)
                    {
                        try
                        {
                            await db.SaveChangesAsync(stoppingToken);
                        }
                        catch (DbUpdateException)
                        {
                            db.ChangeTracker.Clear();
                            var persistedEventIds = await db.VisitedInbox
                                .Where(item => eventIds.Contains(item.EventId))
                                .Select(item => item.EventId)
                                .ToListAsync(stoppingToken);
                            if (persistedEventIds.Count != eventIds.Length)
                            {
                                throw;
                            }
                        }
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
                logger.LogError(exception, "Reading visited events failed; the worker will reconnect.");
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
internal sealed class VisitedInboxProcessor(IServiceScopeFactory scopeFactory, IConfiguration configuration,
    ILogger<VisitedInboxProcessor> logger, TimeProvider timeProvider) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromSeconds(Math.Max(1, configuration.GetValue("Messaging:PollIntervalSeconds", 5)));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<ManagementDbContext>();
                var batch = await db.VisitedInbox.Where(item => item.ProcessedUtc == null)
                    .OrderBy(item => item.ReceivedUtc).Take(100).ToListAsync(stoppingToken);
                if (batch.Count > 0)
                {
                    await using var transaction = await db.Database.BeginTransactionAsync(stoppingToken);
                    var ids = batch.Select(item => item.UrlId).Distinct().ToArray();
                    var urls = await db.Urls.Where(url => ids.Contains(url.Id)).ToDictionaryAsync(url => url.Id, stoppingToken);
                    foreach (var item in batch)
                    {
                        if (urls.TryGetValue(item.UrlId, out var url))
                        {
                            url.RecordVisit();
                        }
                        item.MarkProcessed(timeProvider.GetUtcNow());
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
