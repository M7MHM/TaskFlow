using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using TaskFlow.Infrastructure.Persistence;

namespace TaskFlow.Infrastructure.HealthChecks;

public static class HealthCheckTags
{
    public const string Ready = "ready";
}

internal static class HealthCheckRegistration
{
    public static IServiceCollection AddInfrastructureHealthChecks(this IServiceCollection services, IConfiguration configuration)
    {
        var healthChecks = services.AddHealthChecks()
            .AddDbContextCheck<CatalogDbContext>("catalog-db", tags: [HealthCheckTags.Ready])
            .AddDbContextCheck<TenantDbContext>("tenant-db", tags: [HealthCheckTags.Ready]);

        if (!string.IsNullOrWhiteSpace(configuration.GetConnectionString("Redis")))
        {
            // Degraded, not Unhealthy: the API still works without Redis, so a load balancer must not stop its traffic.
            healthChecks.AddCheck<DistributedCacheHealthCheck>(
                "redis",
                failureStatus: HealthStatus.Degraded,
                tags: [HealthCheckTags.Ready]);
        }

        return services;
    }
}
