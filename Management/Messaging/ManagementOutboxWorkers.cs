using System.Text.Json;
using Confluent.Kafka;
using Microsoft.EntityFrameworkCore;
using URLShortener.Contracts;
using URLShortener.Management.Persistence;

namespace URLShortener.Management.Messaging;

internal abstract class OutboxPublisher : BackgroundService
{
    private readonly IServiceScopeFactory scopeFactory;
    private readonly IProducer<Null, string> producer;
    private readonly ILogger logger;
    protected readonly TimeProvider timeProvider;
    protected IConfiguration Configuration { get; }

    protected OutboxPublisher(IServiceScopeFactory scopeFactory, IProducer<Null, string> producer,
        IConfiguration configuration, ILogger logger, TimeProvider timeProvider)
    {
        this.scopeFactory = scopeFactory;
        this.producer = producer;
        Configuration = configuration;
        this.logger = logger;
        this.timeProvider = timeProvider;
    }

    protected abstract string Topic { get; }
    protected abstract Task<int> PublishBatchAsync(ManagementDbContext db, CancellationToken cancellationToken);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromSeconds(Math.Max(1, Configuration.GetValue("Messaging:PollIntervalSeconds", 5)));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<ManagementDbContext>();
                var count = await PublishBatchAsync(db, stoppingToken);
                if (count > 0)
                {
                    logger.LogInformation("Published {Count} records to {Topic}.", count, Topic);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Outbox publishing to {Topic} failed; the worker will retry.", Topic);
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

    protected async Task PublishAsync<TEvent>(TEvent message, CancellationToken cancellationToken)
    {
        var topicMessage = new Message<Null, string> { Value = JsonSerializer.Serialize(message) };
        await producer.ProduceAsync(Topic, topicMessage, cancellationToken);
    }
}

internal sealed class CreatedOutboxPublisher(IServiceScopeFactory scopeFactory, IProducer<Null, string> producer,
    IConfiguration configuration, ILogger<CreatedOutboxPublisher> logger, TimeProvider timeProvider)
    : OutboxPublisher(scopeFactory, producer, configuration, logger, timeProvider)
{
    protected override string Topic => Configuration["Messaging:CreatedTopic"] ?? "urls-created";

    protected override async Task<int> PublishBatchAsync(ManagementDbContext db, CancellationToken cancellationToken)
    {
        var rows = await db.CreatedOutbox.Where(item => item.PublishedUtc == null)
            .OrderBy(item => item.CreatedUtc).Take(100).ToListAsync(cancellationToken);
        foreach (var row in rows)
        {
            await PublishAsync(new UrlCreatedEvent(row.UrlId, row.OriginalUrl, row.CreatedUtc), cancellationToken);
            row.MarkPublished(timeProvider.GetUtcNow());
        }

        await db.SaveChangesAsync(cancellationToken);
        return rows.Count;
    }
}

internal sealed class DeletedOutboxPublisher(IServiceScopeFactory scopeFactory, IProducer<Null, string> producer,
    IConfiguration configuration, ILogger<DeletedOutboxPublisher> logger, TimeProvider timeProvider)
    : OutboxPublisher(scopeFactory, producer, configuration, logger, timeProvider)
{
    protected override string Topic => Configuration["Messaging:DeletedTopic"] ?? "urls-deleted";

    protected override async Task<int> PublishBatchAsync(ManagementDbContext db, CancellationToken cancellationToken)
    {
        var rows = await db.DeletedOutbox.Where(item => item.PublishedUtc == null)
            .OrderBy(item => item.DeletedUtc).Take(100).ToListAsync(cancellationToken);
        foreach (var row in rows)
        {
            await PublishAsync(new UrlDeletedEvent(row.UrlId, row.DeletedUtc), cancellationToken);
            row.MarkPublished(timeProvider.GetUtcNow());
        }

        await db.SaveChangesAsync(cancellationToken);
        return rows.Count;
    }
}
