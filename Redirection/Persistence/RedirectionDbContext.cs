using Microsoft.EntityFrameworkCore;

namespace URLShortener.Redirection.Persistence;

/// <summary>Redirection service's private mapping, inbox, and outbox storage.</summary>
public sealed class RedirectionDbContext(DbContextOptions<RedirectionDbContext> options) : DbContext(options)
{
    public DbSet<ShortUrlMapping> Mappings => Set<ShortUrlMapping>();
    public DbSet<CreatedInboxRecord> CreatedInbox => Set<CreatedInboxRecord>();
    public DbSet<DeletedInboxRecord> DeletedInbox => Set<DeletedInboxRecord>();
    public DbSet<VisitedOutboxRecord> VisitedOutbox => Set<VisitedOutboxRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var mappings = modelBuilder.Entity<ShortUrlMapping>();
        mappings.ToTable("UrlMappings", table =>
        {
            table.HasCheckConstraint("CK_UrlMappings_Code_Length", "LEN([ShortCode]) = 8");
        });
        mappings.Property(item => item.UrlId).ValueGeneratedNever();
        mappings.Property(item => item.ShortCode).HasColumnType("char(8)").UseCollation("Latin1_General_100_BIN2").IsRequired();
        mappings.Property(item => item.OriginalUrl).HasMaxLength(2048).IsRequired();
        mappings.HasIndex(item => item.ShortCode).IsUnique();

        modelBuilder.Entity<CreatedInboxRecord>().ToTable("CreatedInbox");
        modelBuilder.Entity<CreatedInboxRecord>().HasIndex(item => item.UrlId);
        modelBuilder.Entity<DeletedInboxRecord>().ToTable("DeletedInbox");
        modelBuilder.Entity<DeletedInboxRecord>().HasIndex(item => item.UrlId);

        var outbox = modelBuilder.Entity<VisitedOutboxRecord>();
        outbox.ToTable("VisitedOutbox");
        outbox.Property(item => item.ShortCode).HasColumnType("char(8)").UseCollation("Latin1_General_100_BIN2").IsRequired();
        outbox.HasIndex(item => item.PublishedUtc);
    }
}
