using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace URLShortener.Management.Persistence;

/// <summary>A URL registered by one management-service user.</summary>
public sealed class UrlRecord
{
    private UrlRecord() { }

    public UrlRecord(string originalUrl, string ownerId, DateTimeOffset createdUtc)
    {
        OriginalUrl = originalUrl;
        OwnerId = ownerId;
        CreatedUtc = createdUtc;
    }

    /// <summary>Sequential identifier that is encoded as the short code.</summary>
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public long Id { get; private set; }

    /// <summary>The validated destination URL.</summary>
    [Required]
    [StringLength(2048)]
    public string OriginalUrl { get; private set; } = string.Empty;

    /// <summary>Identity user identifier that owns this URL.</summary>
    [Required]
    [StringLength(450)]
    public string OwnerId { get; private set; } = string.Empty;

    /// <summary>Number of successfully recorded redirects.</summary>
    public long VisitCount { get; private set; }

    /// <summary>Whether the created event has been published.</summary>
    public bool Published { get; private set; }

    /// <summary>UTC creation time.</summary>
    public DateTimeOffset CreatedUtc { get; private set; }

    /// <summary>Marks the URL's created event as published.</summary>
    public void MarkPublished() => Published = true;

    /// <summary>Increments the count after an inbox event is processed.</summary>
    public void RecordVisit() => VisitCount++;
}

/// <summary>Created-event outbox row, committed atomically with its URL.</summary>
public sealed class CreatedOutboxRecord
{
    private CreatedOutboxRecord() { }

    public CreatedOutboxRecord(long urlId, string originalUrl, DateTimeOffset createdUtc)
    {
        EventId = Guid.NewGuid();
        UrlId = urlId;
        OriginalUrl = originalUrl;
        CreatedUtc = createdUtc;
    }

    [Key] public Guid EventId { get; private set; }
    public long UrlId { get; private set; }
    [Required, StringLength(2048)] public string OriginalUrl { get; private set; } = string.Empty;
    public DateTimeOffset CreatedUtc { get; private set; }
    public DateTimeOffset? PublishedUtc { get; private set; }
    public void MarkPublished(DateTimeOffset utc) => PublishedUtc = utc;
}

/// <summary>Deleted-event outbox row, committed atomically with URL removal.</summary>
public sealed class DeletedOutboxRecord
{
    private DeletedOutboxRecord() { }

    public DeletedOutboxRecord(long urlId, DateTimeOffset deletedUtc)
    {
        EventId = Guid.NewGuid();
        UrlId = urlId;
        DeletedUtc = deletedUtc;
    }

    [Key] public Guid EventId { get; private set; }
    public long UrlId { get; private set; }
    public DateTimeOffset DeletedUtc { get; private set; }
    public DateTimeOffset? PublishedUtc { get; private set; }
    public void MarkPublished(DateTimeOffset utc) => PublishedUtc = utc;
}

/// <summary>Deduplication record for a caller-supplied idempotency key.</summary>
public sealed class IdempotencyRecord
{
    private IdempotencyRecord() { }

    public IdempotencyRecord(string ownerId, string key, string requestHash, long urlId)
    {
        OwnerId = ownerId;
        Key = key;
        RequestHash = requestHash;
        UrlId = urlId;
        CreatedUtc = DateTimeOffset.UtcNow;
    }

    [Key] public long Id { get; private set; }
    [Required, StringLength(450)] public string OwnerId { get; private set; } = string.Empty;
    [Required, StringLength(128)] public string Key { get; private set; } = string.Empty;
    [Required, StringLength(64)] public string RequestHash { get; private set; } = string.Empty;
    public long UrlId { get; private set; }
    public DateTimeOffset CreatedUtc { get; private set; }
}

/// <summary>Inbox record for a visit event received from the redirection service.</summary>
public sealed class VisitedInboxRecord
{
    private VisitedInboxRecord() { }

    public VisitedInboxRecord(Guid eventId, long urlId, DateTimeOffset visitedUtc)
    {
        EventId = eventId;
        UrlId = urlId;
        VisitedUtc = visitedUtc;
        ReceivedUtc = DateTimeOffset.UtcNow;
    }

    [Key] public Guid EventId { get; private set; }
    public long UrlId { get; private set; }
    public DateTimeOffset VisitedUtc { get; private set; }
    public DateTimeOffset ReceivedUtc { get; private set; }
    public DateTimeOffset? ProcessedUtc { get; private set; }
    public void MarkProcessed(DateTimeOffset utc) => ProcessedUtc = utc;
}
