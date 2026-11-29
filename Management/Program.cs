using System.ComponentModel.DataAnnotations;
using Confluent.Kafka;
using Microsoft.EntityFrameworkCore;
using URLShortener.Contracts;
using URLShortener.Management.Messaging;
using URLShortener.Management.Persistence;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
builder.Services.AddSingleton(TimeProvider.System);

var connectionString = builder.Configuration.GetConnectionString("management")
    ?? throw new InvalidOperationException("Connection string 'management' is required.");
var shortUrlBaseAddress = builder.Configuration["ShortUrl:BaseAddress"]
    ?? (builder.Environment.IsDevelopment()
        ? "http://localhost:5000"
        : throw new InvalidOperationException("ShortUrl:BaseAddress must be configured outside development."));
builder.Services.AddDbContext<ManagementDbContext>(options => options.UseSqlServer(connectionString));
builder.Services.AddScoped<ManagementService>();

var producerConfig = new ProducerConfig
{
    BootstrapServers = builder.Configuration["Kafka:BootstrapServers"] ?? builder.Configuration.GetConnectionString("kafka") ?? "localhost:9092",
    EnableIdempotence = true,
    Acks = Acks.All
};
builder.Services.AddSingleton<IProducer<Null, string>>(_ => new ProducerBuilder<Null, string>(producerConfig).Build());
builder.Services.AddHostedService<CreatedOutboxPublisher>();
builder.Services.AddHostedService<DeletedOutboxPublisher>();
builder.Services.AddHostedService<VisitedInboxWorker>();
builder.Services.AddHostedService<VisitedInboxProcessor>();

var app = builder.Build();
await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ManagementDbContext>();
    await db.Database.MigrateAsync();
}
app.UseExceptionHandler();
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapPost("/api/urls", async Task<IResult> (ShortenUrlRequest request, HttpContext context, ManagementService service,
    CancellationToken cancellationToken) =>
{
    if (!TryGetOwner(context, out var ownerId))
    {
        return TypedResults.Unauthorized();
    }

    var validationResults = new List<ValidationResult>();
    if (!Validator.TryValidateObject(request, new ValidationContext(request), validationResults, validateAllProperties: true))
    {
        return TypedResults.ValidationProblem(validationResults
            .GroupBy(result => result.MemberNames.FirstOrDefault() ?? nameof(request.OriginalUrl))
            .ToDictionary(group => group.Key, group => group.Select(result => result.ErrorMessage ?? "Invalid value.").ToArray()));
    }

    var idempotencyKey = context.Request.Headers["Idempotency-Key"].ToString();
    if (string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Length > 128)
    {
        return TypedResults.BadRequest(new { error = "A valid Idempotency-Key header is required." });
    }

    var (url, conflict) = await service.CreateAsync(ownerId, request.OriginalUrl, idempotencyKey, cancellationToken);
    if (conflict)
    {
        return TypedResults.Conflict(new { error = "This idempotency key was already used for a different URL." });
    }

    if (url is null)
    {
        return TypedResults.Conflict(new { error = "The URL identifier is no longer available." });
    }

    var result = ToResponse(url, shortUrlBaseAddress);
    return TypedResults.Created($"/api/urls/{url.Id}", result);
})
.WithName("CreateShortUrl");

app.MapGet("/api/urls", async Task<IResult> (HttpContext context, ManagementService service,
    CancellationToken cancellationToken) =>
{
    if (!TryGetOwner(context, out var ownerId))
    {
        return TypedResults.Unauthorized();
    }

    var urls = await service.ListAsync(ownerId, cancellationToken);
    return TypedResults.Ok(urls.Select(url => ToResponse(url, shortUrlBaseAddress)));
})
.WithName("ListShortUrls");

app.MapGet("/api/urls/{id:long}", async Task<IResult> (long id, HttpContext context, ManagementService service,
    CancellationToken cancellationToken) =>
{
    if (!TryGetOwner(context, out var ownerId))
    {
        return TypedResults.Unauthorized();
    }

    var url = await service.FindAsync(ownerId, id, cancellationToken);
    return url is null
        ? TypedResults.NotFound()
        : TypedResults.Ok(ToResponse(url, shortUrlBaseAddress));
})
.WithName("GetShortUrl");

app.MapDelete("/api/urls/{id:long}", async Task<IResult> (long id, HttpContext context, ManagementService service,
    CancellationToken cancellationToken) =>
{
    if (!TryGetOwner(context, out var ownerId))
    {
        return TypedResults.Unauthorized();
    }

    return await service.DeleteAsync(ownerId, id, cancellationToken) ? TypedResults.NoContent() : TypedResults.NotFound();
})
.WithName("DeleteShortUrl");

app.MapDefaultEndpoints();
app.Run();

static bool TryGetOwner(HttpContext context, out string ownerId)
{
    ownerId = context.Request.Headers["X-User-Id"].ToString();
    return !string.IsNullOrWhiteSpace(ownerId);
}

static UrlDetailsResponse ToResponse(UrlRecord url, string baseAddress)
{
    var code = ShortCodeCodec.Encode(url.Id);
    return new UrlDetailsResponse(url.Id, url.OriginalUrl, code,
        $"{baseAddress.TrimEnd('/')}/{code}", url.VisitCount, url.CreatedUtc);
}
