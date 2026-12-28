namespace NexusCRM.Api.Common;

public static class CorsPolicies
{
    /// <summary>Policy used by the Angular client.</summary>
    public const string Spa = "spa";

    public static IServiceCollection AddSpaCors(this IServiceCollection services, IConfiguration configuration)
    {
        var origins = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
        if (origins.Length == 0)
        {
            origins = ["http://localhost:4200"];
        }

        services.AddCors(options => options.AddPolicy(Spa, policy => policy
            .WithOrigins(origins)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .WithExposedHeaders(CorrelationIdMiddleware.HeaderName)));

        return services;
    }
}
