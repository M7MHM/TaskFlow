using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using TaskFlow.Infrastructure.HealthChecks;

namespace TaskFlow.Api.Extensions;

/// <summary>
/// Liveness and readiness probes. Anonymous (so TenantResolutionMiddleware skips them), outside the "auth" rate-limit
/// policy, and not controllers (so Swagger neither lists nor locks them).
/// </summary>
/// <remarks>Deliberately duplicated in TaskFlow.Notifications (Health/HealthEndpoints): the services share only Contracts.</remarks>
public static class HealthEndpoints
{
    public const string LivePath = "/health/live";
    public const string ReadyPath = "/health/ready";

    public static IEndpointRouteBuilder MapHealthEndpoints(this IEndpointRouteBuilder endpoints)
    {
        // Live: no checks. 200 while the process can serve HTTP; an orchestrator restarts the container otherwise.
        endpoints.MapHealthChecks(LivePath, new HealthCheckOptions
        {
            Predicate = _ => false,
            ResponseWriter = WriteJsonAsync,
        }).AllowAnonymous();

        // Ready: every "ready" dependency. 503 while one is down, so a load balancer stops routing here meanwhile.
        endpoints.MapHealthChecks(ReadyPath, new HealthCheckOptions
        {
            Predicate = check => check.Tags.Contains(HealthCheckTags.Ready),
            ResponseWriter = WriteJsonAsync,
        }).AllowAnonymous();

        return endpoints;
    }

    // Status, duration and description per check. Exception text is never written: probes are anonymous, and connection
    // errors can reveal host names and credentials. It is logged by the health check service instead.
    private static Task WriteJsonAsync(HttpContext context, HealthReport report) =>
        context.Response.WriteAsJsonAsync(new
        {
            status = report.Status.ToString(),
            totalDurationMs = Math.Round(report.TotalDuration.TotalMilliseconds, 1),
            checks = report.Entries.Select(entry => new
            {
                name = entry.Key,
                status = entry.Value.Status.ToString(),
                durationMs = Math.Round(entry.Value.Duration.TotalMilliseconds, 1),
                description = entry.Value.Description,
            }),
        });
}
