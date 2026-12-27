using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LocalConnect.Infrastructure.Persistence;

/// <summary>Lets `dotnet ef` build migrations without a running database or secrets.</summary>
public sealed class DesignTimeFactory : IDesignTimeDbContextFactory<LocalConnectDbContext>
{
    public LocalConnectDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<LocalConnectDbContext>()
            .UseNpgsql(
                "Host=localhost;Database=design",
                o => o.MigrationsHistoryTable(HistoryRepository.DefaultTableName, LocalConnectDbContext.Schema))
            .Options);
}
