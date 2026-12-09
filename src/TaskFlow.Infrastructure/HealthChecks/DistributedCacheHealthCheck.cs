using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace TaskFlow.Infrastructure.HealthChecks;

/// <summary>Reads one (absent) key from the shared L2 cache: succeeds only if Redis answers.</summary>
internal sealed class DistributedCacheHealthCheck(IDistributedCache cache) : IHealthCheck
{
    private const string ProbeKey = "health:probe";

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await cache.GetAsync(ProbeKey, cancellationToken);
            return HealthCheckResult.Healthy();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The exception is kept for logs; the HTTP response shows only the description.
            return new HealthCheckResult(context.Registration.FailureStatus, "The distributed cache is unreachable.", exception);
        }
    }
}
