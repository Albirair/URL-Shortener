using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace URLShortener.Redirection.Persistence;

/// <summary>Short-code mapping owned by the redirection service.</summary>
public sealed class ShortUrlMapping
{
    private ShortUrlMapping() { }

    public ShortUrlMapping(string shortCode, string originalUrl)
    {
        ShortCode = shortCode;
        OriginalUrl = originalUrl;
    }

    [Key]
    [Required, StringLength(8)]
    public string ShortCode { get; private set; } = string.Empty;

    [Required, StringLength(2048)]
    public string OriginalUrl { get; private set; } = string.Empty;
}

/// <summary>Inbox deduplication record for a URL-created event.</summary>
public sealed class CreatedInboxRecord
{
    private CreatedInboxRecord() { }
    public CreatedInboxRecord(long urlId, string originalUrl, DateTimeOffset receivedUtc)
    {
        UrlId = urlId;
        OriginalUrl = originalUrl;
        ReceivedUtc = receivedUtc;
    }
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.None)]
    public long UrlId { get; private set; }
    [Required, StringLength(2048)] public string OriginalUrl { get; private set; } = string.Empty;
    public DateTimeOffset ReceivedUtc { get; private set; }
    public DateTimeOffset? ProcessedUtc { get; private set; }
    public void MarkProcessed(DateTimeOffset utc) => ProcessedUtc = utc;
}

/// <summary>Inbox and deletion tombstone for a URL-deleted event.</summary>
public sealed class DeletedInboxRecord
{
    private DeletedInboxRecord() { }
    public DeletedInboxRecord(long urlId, DateTimeOffset receivedUtc)
    {
        UrlId = urlId;
        ReceivedUtc = receivedUtc;
    }
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.None)]
    public long UrlId { get; private set; }
    public DateTimeOffset ReceivedUtc { get; private set; }
    public DateTimeOffset? ProcessedUtc { get; private set; }
    public void MarkProcessed(DateTimeOffset utc) => ProcessedUtc = utc;
}

/// <summary>Visited-event outbox row written atomically with a successful redirect lookup.</summary>
public sealed class VisitedOutboxRecord
{
    private VisitedOutboxRecord() { }
    public VisitedOutboxRecord(string shortCode, DateTimeOffset visitedUtc)
    {
        EventId = Guid.NewGuid();
        ShortCode = shortCode;
        VisitedUtc = visitedUtc;
    }
    [Key] public Guid EventId { get; private set; }
    [Required, StringLength(8)] public string ShortCode { get; private set; } = string.Empty;
    public DateTimeOffset VisitedUtc { get; private set; }
    public DateTimeOffset? PublishedUtc { get; private set; }
    public void MarkPublished(DateTimeOffset utc) => PublishedUtc = utc;
}
