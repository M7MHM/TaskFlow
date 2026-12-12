using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TaskFlow.Infrastructure.Persistence;

namespace TaskFlow.Infrastructure.HealthChecks;

/// <summary>Tags that select which health checks an endpoint runs.</summary>
public static class HealthCheckTags
{
    /// <summary>
    /// Dependencies the API needs to serve traffic (databases, cache, broker). /health/ready runs only these;
    /// /health/live runs none, so a slow dependency never gets a healthy process restarted.
    /// </summary>
    public const string Ready = "ready";
}

internal static class HealthCheckRegistration
{
    public static IServiceCollection AddInfrastructureHealthChecks(this IServiceCollection services, IConfiguration configuration)
    {
        // CanConnectAsync on each context: proves the server is reachable with these credentials, nothing more.
        var healthChecks = services.AddHealthChecks()
            .AddDbContextCheck<CatalogDbContext>("catalog-db", tags: [HealthCheckTags.Ready])
            .AddDbContextCheck<TenantDbContext>("tenant-db", tags: [HealthCheckTags.Ready]);

        // Only when Redis is configured: without it the cache is memory-only and there is nothing to check.
        if (!string.IsNullOrWhiteSpace(configuration.GetConnectionString("Redis")))
        {
            healthChecks.AddCheck<DistributedCacheHealthCheck>("redis", tags: [HealthCheckTags.Ready]);
        }

        // The message bus check is registered by MassTransit itself (see MessagingRegistration), tagged "ready".
        return services;
    }
}
