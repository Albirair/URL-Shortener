using Microsoft.EntityFrameworkCore;

namespace URLShortener.Management.Persistence;

/// <summary>Management service's private URL, outbox, idempotency, and inbox storage.</summary>
public sealed class ManagementDbContext(DbContextOptions<ManagementDbContext> options) : DbContext(options)
{
    public DbSet<UrlRecord> Urls => Set<UrlRecord>();
    public DbSet<CreatedOutboxRecord> CreatedOutbox => Set<CreatedOutboxRecord>();
    public DbSet<DeletedOutboxRecord> DeletedOutbox => Set<DeletedOutboxRecord>();
    public DbSet<IdempotencyRecord> IdempotencyRequests => Set<IdempotencyRecord>();
    public DbSet<VisitedInboxRecord> VisitedInbox => Set<VisitedInboxRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var urls = modelBuilder.Entity<UrlRecord>();
        urls.ToTable("Urls", table =>
        {
            table.HasCheckConstraint("CK_Urls_Id_Capacity", "[Id] >= 0 AND [Id] < 281474976710656");
            table.HasCheckConstraint("CK_Urls_VisitCount_NonNegative", "[VisitCount] >= 0");
        });
        urls.Property(url => url.Id).UseIdentityColumn(seed: 0, increment: 1);
        urls.Property(url => url.OriginalUrl).HasMaxLength(2048).IsRequired();
        urls.Property(url => url.OwnerId).HasMaxLength(450).IsRequired();
        urls.Property(url => url.VisitCount).HasDefaultValue(0L);
        urls.HasIndex(url => new { url.OwnerId, url.CreatedUtc });

        modelBuilder.Entity<CreatedOutboxRecord>().HasKey(record => record.UrlId);
        modelBuilder.Entity<CreatedOutboxRecord>().ToTable("CreatedOutbox");
        modelBuilder.Entity<CreatedOutboxRecord>().HasIndex(item => item.PublishedUtc);
        modelBuilder.Entity<DeletedOutboxRecord>().HasKey(record => record.UrlId);
        modelBuilder.Entity<DeletedOutboxRecord>().ToTable("DeletedOutbox");
        modelBuilder.Entity<DeletedOutboxRecord>().HasIndex(item => item.PublishedUtc);

        var idempotency = modelBuilder.Entity<IdempotencyRecord>();
        idempotency.ToTable("IdempotencyRequests");
        idempotency.HasIndex(item => new { item.OwnerId, item.Key }).IsUnique();
        idempotency.Property(item => item.OwnerId).HasMaxLength(450).IsRequired();
        idempotency.Property(item => item.Key).HasMaxLength(128).IsRequired();
        idempotency.Property(item => item.RequestHash).HasMaxLength(64).IsRequired();

        var inbox = modelBuilder.Entity<VisitedInboxRecord>();
        inbox.ToTable("VisitedInbox");
        inbox.HasIndex(item => item.ProcessedUtc);
    }
}
