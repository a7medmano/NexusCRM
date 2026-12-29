using NexusCRM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace NexusCRM.Tests.Integration;

/// <summary>
/// Gives the integration suite a database of its own: a real PostgreSQL database created for
/// this run, migrated with the project's real migrations, and dropped afterwards. The server
/// comes from TEST_DATABASE_CONNECTION; when that is unset the tests are skipped rather than
/// silently passing against nothing.
///
/// Pointing the variable at a Neon (or any) PostgreSQL server works, because the fixture only
/// ever creates and drops its own uniquely named database.
/// </summary>
[Trait("Category", "Integration")]
public sealed class PostgresFixture : IAsyncLifetime
{
    public const string ConnectionVariable = "TEST_DATABASE_CONNECTION";

    private static readonly string? AdminConnectionString =
        Environment.GetEnvironmentVariable(ConnectionVariable);

    public string? ConnectionString { get; private set; }

    public bool IsAvailable => !string.IsNullOrWhiteSpace(AdminConnectionString);

    private string? DatabaseName { get; set; }

    public async Task InitializeAsync()
    {
        if (!IsAvailable)
        {
            return;
        }

        // The admin connection keeps the database the caller named (Neon projects do not all
        // have a database called "postgres"); only the pooling is turned off, because this
        // connection creates and drops other databases.
        var builder = new NpgsqlConnectionStringBuilder(AdminConnectionString)
        {
            Pooling = false,
        };

        var databaseName = "nexuscrm_test_" + Guid.NewGuid().ToString("N")[..12];

        await using (var connection = new NpgsqlConnection(builder.ConnectionString))
        {
            await connection.OpenAsync();
            await using var create = connection.CreateCommand();
            create.CommandText = $"CREATE DATABASE \"{databaseName}\"";
            await create.ExecuteNonQueryAsync();
        }

        builder.Database = databaseName;
        ConnectionString = builder.ConnectionString;

        await using var dbContext = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>()
                .UseNpgsql(ConnectionString, npgsql => npgsql
                    .MigrationsAssembly(PersistenceServiceCollectionExtensions.MigrationsAssembly))
                .Options,
            new NexusCRM.Infrastructure.Tenancy.NullTenantContext());

        await dbContext.Database.MigrateAsync();
        DatabaseName = databaseName;
    }

    public async Task DisposeAsync()
    {
        if (!IsAvailable || DatabaseName is null)
        {
            return;
        }

        var builder = new NpgsqlConnectionStringBuilder(AdminConnectionString)
        {
            Pooling = false,
        };

        NpgsqlConnection.ClearAllPools();

        await using var connection = new NpgsqlConnection(builder.ConnectionString);
        await connection.OpenAsync();
        await using var drop = connection.CreateCommand();
        drop.CommandText = $"DROP DATABASE IF EXISTS \"{DatabaseName}\" WITH (FORCE)";
        await drop.ExecuteNonQueryAsync();
    }
}

/// <summary>Shared by every integration test class in the collection.</summary>
[CollectionDefinition(Name)]
[Trait("Category", "Integration")]
public sealed class PostgresCollection : ICollectionFixture<PostgresFixture>
{
    public const string Name = "postgres";
}
