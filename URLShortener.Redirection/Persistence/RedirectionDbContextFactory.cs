using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace URLShortener.Redirection.Persistence;

/// <summary>Creates the redirection database model for EF Core tooling.</summary>
public sealed class RedirectionDbContextFactory : IDesignTimeDbContextFactory<RedirectionDbContext>
{
    public RedirectionDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<RedirectionDbContext>()
            .UseSqlServer("Server=localhost;Database=UrlShortenerRedirection;Trusted_Connection=True;TrustServerCertificate=True")
            .Options;
        return new RedirectionDbContext(options);
    }
}
