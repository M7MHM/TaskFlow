using TaskFlow.Application.Abstractions;

namespace TaskFlow.Api.Middleware;

internal sealed class TenantResolutionMiddleware(RequestDelegate next)
{
    // ITenantSetter is injected per request here, NOT through the constructor: conventional middleware
    // is constructed once (effectively a singleton), and ITenantSetter is scoped, so a constructor
    // dependency would capture the first request's instance and leak it into every later request.
    public async Task InvokeAsync(HttpContext context, ITenantSetter tenantSetter)
    {
        // Login and register-tenant have no tenant yet; authorization decides what anonymous callers may reach.
        if (context.User.Identity?.IsAuthenticated != true)
        {
            await next(context);
            return;
        }

        // The tenant comes ONLY from the validated token — never from a header, query string or body.
        var claim = context.User.FindFirst(CustomClaims.TenantId)?.Value;

        if (!Guid.TryParse(claim, out var tenantId) || tenantId == Guid.Empty)
        {
            await Results.Problem(
                    statusCode: StatusCodes.Status401Unauthorized,
                    title: "Unauthorized",
                    detail: "Token has no valid tenant.")
                .ExecuteAsync(context);
            return;
        }

        tenantSetter.SetTenant(tenantId);

        await next(context);
    }
}
