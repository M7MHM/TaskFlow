using System.Net;
using Microsoft.AspNetCore.Mvc;

namespace TaskFlow.Notifications.Security;

internal sealed class ActiveTenantFilter(TenantStatusClient tenantStatus, ILogger<ActiveTenantFilter> logger) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var httpContext = context.HttpContext;
        var cancellationToken = httpContext.RequestAborted;

        try
        {
            using var response = await tenantStatus.GetStatusAsync(
                httpContext.Request.Headers.Authorization.ToString(),
                cancellationToken);

            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(cancellationToken);

                return Results.Problem(
                    statusCode: StatusCodes.Status401Unauthorized,
                    title: "Unauthorized",
                    detail: problem?.Detail);
            }

            response.EnsureSuccessStatusCode();
        }
        catch (Exception exception) when (
            exception is HttpRequestException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(exception, "The tenant status could not be read from the API");

            return Results.Problem(
                statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "Service unavailable",
                detail: "The organization's status could not be checked. Try again later.");
        }

        return await next(context);
    }
}
