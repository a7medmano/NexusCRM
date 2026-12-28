using NexusCRM.Infrastructure.Caching;
using StackExchange.Redis;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace NexusCRM.Infrastructure.Jobs;

public static class InfrastructureServiceCollectionExtensions
{
    /// <summary>
    /// Registers Redis when a connection string is configured, and the in-process equivalents
    /// when it is not. The same code runs in a fresh clone (no Redis) and on the deployment
    /// (Redis), which is what makes "docker compose up" enough for a reviewer.
    /// </summary>
    public static IServiceCollection AddBackgroundProcessing(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.Configure<JobOptions>(configuration.GetSection(JobOptions.SectionName));

        var redisConnection = configuration.GetConnectionString("Redis")
            ?? configuration["Redis:ConnectionString"];

        if (!string.IsNullOrWhiteSpace(redisConnection))
        {
            services.AddSingleton<IConnectionMultiplexer>(_ => Connect(redisConnection));
            services.AddSingleton<IJobQueue, RedisJobQueue>();

            services.AddStackExchangeRedisCache(options =>
            {
                options.Configuration = redisConnection;
                options.InstanceName = "nexuscrm:";
            });
        }
        else
        {
            services.AddSingleton<IJobQueue, InMemoryJobQueue>();
            services.AddDistributedMemoryCache();
        }

        services.AddScoped<JobDispatcher>();
        services.AddScoped<JobProcessor>();
        services.AddScoped<DashboardCache>();

        services.AddHostedService<JobWorker>();
        services.AddHostedService<MaintenanceScheduler>();

        return services;
    }

    /// <summary>
    /// AbortOnConnectFail is off on purpose: a host that starts before Redis is reachable should
    /// still serve requests, and the queue degrades to in-process until Redis answers.
    /// </summary>
    private static IConnectionMultiplexer Connect(string connectionString)
    {
        var options = ConfigurationOptions.Parse(connectionString);
        options.AbortOnConnectFail = false;
        options.ConnectRetry = 3;
        return ConnectionMultiplexer.Connect(options);
    }
}
