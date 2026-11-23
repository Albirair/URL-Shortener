using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace URLShortener.Management.Persistence;

/// <summary>Creates the management database model for EF Core tooling.</summary>
public sealed class ManagementDbContextFactory : IDesignTimeDbContextFactory<ManagementDbContext>
{
    public ManagementDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<ManagementDbContext>()
            .UseSqlServer("Server=localhost;Database=UrlShortenerManagement;Trusted_Connection=True;TrustServerCertificate=True")
            .Options;
        return new ManagementDbContext(options);
    }
}
