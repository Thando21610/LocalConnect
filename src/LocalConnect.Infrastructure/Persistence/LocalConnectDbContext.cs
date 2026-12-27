using Microsoft.EntityFrameworkCore;

namespace LocalConnect.Infrastructure.Persistence;

public sealed class LocalConnectDbContext(DbContextOptions<LocalConnectDbContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.HasDefaultSchema("localconnect");
    }
}