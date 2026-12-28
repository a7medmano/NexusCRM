using NexusCRM.Infrastructure.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace NexusCRM.Infrastructure.Persistence;

/// <summary>
/// Lets <c>dotnet ef</c> build the model without a running API. Migrations are generated offline
/// from the model, so the connection string only has to be syntactically valid.
/// </summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var connectionString =
            Environment.GetEnvironmentVariable("CONNECTIONSTRINGS__DEFAULT")
            ?? Environment.GetEnvironmentVariable("ConnectionStrings__Default")
            ?? "Host=localhost;Port=5432;Database=nexuscrm;Username=postgres;Password=postgres";

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(connectionString, npgsql => npgsql
                .MigrationsAssembly(PersistenceServiceCollectionExtensions.MigrationsAssembly))
            .Options;

        return new AppDbContext(options, new NullTenantContext());
    }
}
