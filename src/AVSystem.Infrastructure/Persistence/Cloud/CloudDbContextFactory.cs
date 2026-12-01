using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace AVSystem.Infrastructure.Persistence.Cloud;

public sealed class CloudDbContextFactory : IDesignTimeDbContextFactory<CloudDbContext>
{
    public CloudDbContext CreateDbContext(string[] args)
    {
        var builder = new DbContextOptionsBuilder<CloudDbContext>();
        builder.UseNpgsql("Host=localhost;Port=5432;Database=avsystem;Username=postgres;Password=postgres");
        return new CloudDbContext(builder.Options);
    }
}
