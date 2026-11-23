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
            table.HasCheckConstraint("CK_UrlMappings_OriginalUrl_Http",
                "(LOWER([OriginalUrl]) LIKE N'http://[!-~]%' OR LOWER([OriginalUrl]) LIKE N'https://[!-~]%') AND [OriginalUrl] COLLATE Latin1_General_100_BIN2 NOT LIKE N'%[^!-~]%'");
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
