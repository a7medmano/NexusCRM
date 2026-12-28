using NexusCRM.Domain;
using NexusCRM.Infrastructure.Security;
using NexusCRM.Infrastructure.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace NexusCRM.Infrastructure.Persistence;

public static class PersistenceServiceCollectionExtensions
{
    /// <summary>The assembly that owns the schema history. Kept out of the API project on purpose.</summary>
    public const string MigrationsAssembly = "NexusCRM.Migrations.PostgreSql";

    public static IServiceCollection AddPersistence(this IServiceCollection services, IConfiguration configuration)
    {
        // TimeProvider is the clock the context stamps CreatedAt/UpdatedAt with; tests replace it
        // with a fake, which is why it is not DateTimeOffset.UtcNow inside the entities.
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IPasswordHasher, AspNetPasswordHasher>();

        // One TenantContext instance per scope, reachable both as the concrete type (so the
        // authentication middleware and the job worker can set it) and as ITenantContext (so the
        // context and the services read it).
        services.AddScoped<TenantContext>();
        services.AddScoped<ITenantContext>(provider => provider.GetRequiredService<TenantContext>());

        services.AddScoped<DatabaseSeeder>();

        services.AddDbContext<AppDbContext>((serviceProvider, options) =>
        {
            var configuration = serviceProvider.GetRequiredService<IConfiguration>();
            var connectionString = configuration.GetConnectionString("Default") ?? string.Empty;

            // No retrying execution strategy: correctness here comes from explicit transactions
            // and unique constraints, and a retrying strategy refuses user transactions. A
            // transient failure surfaces as a 503 the client can replay with the same
            // Idempotency-Key.
            options.UseNpgsql(connectionString, npgsql => npgsql
                .MigrationsAssembly(MigrationsAssembly)
                .MigrationsHistoryTable("__EFMigrationsHistory", "public"));
        });

        return services;
    }
}
