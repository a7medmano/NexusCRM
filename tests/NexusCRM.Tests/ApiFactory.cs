using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace NexusCRM.Tests;

/// <summary>
/// Boots the real HTTP pipeline in memory against a real PostgreSQL database. There is no
/// in-memory provider anywhere in this project on purpose: the things under test are query
/// filters, unique constraints and transactions, and an in-memory provider has none of them.
///
/// The background worker is switched off so a test can decide when a job runs; the processor is
/// still the production one, resolved from the same container.
/// </summary>
public sealed class ApiFactory(string connectionString, bool seed = true) : WebApplicationFactory<Program>
{
    /// <summary>The password the seeder gives every demo account.</summary>
    public const string DemoPassword = "DemoPass!123";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = connectionString,
                ["ConnectionStrings:Redis"] = "",
                ["Database:MigrateOnStartup"] = "false",
                ["Jwt:Issuer"] = "NexusCRM",
                ["Jwt:Audience"] = "NexusCRMClient",
                ["Jwt:SigningKey"] = "test-signing-key-that-is-definitely-long-enough-0123456789",
                ["Jwt:AccessTokenMinutes"] = "15",
                ["Jobs:Enabled"] = "false",
                ["Seed:Enabled"] = seed ? "true" : "false",
                ["Seed:DemoPassword"] = DemoPassword,
                ["RateLimit:AuthPermitPerMinute"] = "1000",
                ["RateLimit:WritePermitPerMinute"] = "10000",
                ["RateLimit:ReadPermitPerMinute"] = "10000",
            }));
    }
}
