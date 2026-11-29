using Confluent.Kafka;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using StackExchange.Redis;
using URLShortener.Contracts;
using URLShortener.Redirection.Messaging;
using URLShortener.Redirection.Persistence;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();
builder.Services.AddProblemDetails();
builder.Services.AddSingleton(TimeProvider.System);

var connectionString = builder.Configuration.GetConnectionString("redirection")
    ?? throw new InvalidOperationException("Connection string 'redirection' is required.");
builder.Services.AddDbContext<RedirectionDbContext>(options => options.UseSqlServer(connectionString));

var redisConnection = builder.Configuration.GetConnectionString("redis");
if (string.IsNullOrWhiteSpace(redisConnection))
{
    throw new InvalidOperationException("Connection string 'redis' is required.");
}

builder.Services.AddStackExchangeRedisCache(options =>
{
    options.Configuration = redisConnection;
    options.InstanceName = builder.Configuration["Cache:InstanceName"] ?? "urlshortener:";
});

var producerConfig = new ProducerConfig
{
    BootstrapServers = builder.Configuration["Kafka:BootstrapServers"] ?? builder.Configuration.GetConnectionString("kafka") ?? "localhost:9092",
    EnableIdempotence = true,
    Acks = Acks.All
};
builder.Services.AddSingleton<IProducer<Null, string>>(_ => new ProducerBuilder<Null, string>(producerConfig).Build());
builder.Services.AddHostedService<RedirectionInboxWorker>();
builder.Services.AddHostedService<CreatedInboxProcessor>();
builder.Services.AddHostedService<DeletedInboxProcessor>();
builder.Services.AddHostedService<VisitedOutboxWorker>();
var app = builder.Build();
await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<RedirectionDbContext>();
    await db.Database.MigrateAsync();
}
app.UseExceptionHandler();

app.MapGet("/{shortCode}", async Task<IResult> (string shortCode, RedirectionDbContext db, IDistributedCache cache,
    IConfiguration configuration, ILogger<Program> logger, TimeProvider timeProvider,
    CancellationToken cancellationToken) =>
{
    if (!ShortCodeCodec.TryDecode(shortCode, out _))
    {
        return TypedResults.NotFound();
    }

    var cacheKey = $"mapping:{shortCode}";
    string? cached = null;
    try
    {
        cached = await cache.GetStringAsync(cacheKey, cancellationToken);
    }
    catch (RedisException exception)
    {
        logger.LogWarning(exception, "Redis lookup failed; resolving short code from SQL Server.");
    }

    await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
    if (cached is null)
    {
        var mapping = await db.Mappings.AsNoTracking()
            .SingleOrDefaultAsync(item => item.ShortCode == shortCode, cancellationToken);
        if (mapping is null)
        {
            await transaction.CommitAsync(cancellationToken);
            return TypedResults.NotFound();
        }

        cached = mapping.OriginalUrl;
        try
        {
            var cacheDuration = TimeSpan.FromSeconds(configuration.GetValue("Cache:ExpirationSeconds", 300));
            await cache.SetStringAsync(cacheKey, cached,
                new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = cacheDuration }, cancellationToken);
        }
        catch (RedisException exception)
        {
            logger.LogWarning(exception, "Redis write failed; redirecting from the SQL Server result.");
        }
    }

    db.VisitedOutbox.Add(new VisitedOutboxRecord(shortCode, timeProvider.GetUtcNow()));
    await db.SaveChangesAsync(cancellationToken);
    await transaction.CommitAsync(cancellationToken);
    return TypedResults.Redirect(cached, permanent: false, preserveMethod: false);
})
.WithName("RedirectShortCode");

app.MapDefaultEndpoints();
app.Run();
