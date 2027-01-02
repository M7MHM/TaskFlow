using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.JsonWebTokens;
using TaskFlow.Api.Extensions;
using TaskFlow.Application.Abstractions;
using TaskFlow.Domain.Users;

namespace TaskFlow.Api.Middleware;

internal sealed class TenantResolutionMiddleware(
    RequestDelegate next,
    ILogger<TenantResolutionMiddleware> logger)
{
    private const string InactiveOrUnknownTenantDetail = "The organization is inactive or unknown.";

    public async Task InvokeAsync(
        HttpContext context,
        ITenantSetter tenantSetter,
        ITenantStatus tenantStatus)
    {
        if (context.GetEndpoint()?.Metadata.GetMetadata<IAllowAnonymous>() is not null)
        {
            await next(context);
            return;
        }

        if (context.User.Identity?.IsAuthenticated != true)
        {
            await next(context);
            return;
        }

        var claim = context.User.FindFirst(CustomClaims.TenantId)?.Value;

        if (!Guid.TryParse(claim, out var tenantId) || tenantId == Guid.Empty)
        {
            await WriteUnauthorizedAsync(context, "Token has no valid tenant.");
            return;
        }

        if (!Guid.TryParse(context.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out var userId) || userId == Guid.Empty)
        {
            await WriteUnauthorizedAsync(context, "Token has no valid subject.");
            return;
        }

        if (!IsKnownRole(context.User.FindFirst(CustomClaims.Role)?.Value))
        {
            await WriteUnauthorizedAsync(context, "Token has no valid role.");
            return;
        }

        if (!await tenantStatus.IsActiveAsync(tenantId, context.RequestAborted))
        {
            await WriteUnauthorizedAsync(context, InactiveOrUnknownTenantDetail);
            return;
        }

        tenantSetter.SetTenant(tenantId);

        Activity.Current?.SetTag("tenant.id", tenantId.ToString());
        Activity.Current?.SetTag("user.id", userId.ToString());

        using var scope = logger.BeginRequestScope(context.User);

        await next(context);
    }

    private static bool IsKnownRole(string? role) =>
        role is not null && Enum.GetNames<UserRole>().Contains(role, StringComparer.Ordinal);

    private static Task WriteUnauthorizedAsync(HttpContext context, string detail) =>
        Results.Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Unauthorized",
                detail: detail)
            .ExecuteAsync(context);
}
