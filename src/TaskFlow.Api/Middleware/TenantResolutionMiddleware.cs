using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using TaskFlow.Application.Abstractions;
using TaskFlow.Domain.Users;
using TaskFlow.Infrastructure.Caching;

namespace TaskFlow.Api.Middleware;

internal sealed class TenantResolutionMiddleware(RequestDelegate next, IOptions<CachingOptions> cachingOptions)
{
    private const string InactiveOrUnknownTenantDetail = "The organization is inactive or unknown.";

    // Also how long a deactivated tenant's tokens keep working. Both values are set because the in-process copy would
    // otherwise use the longer app-wide default.
    private readonly HybridCacheEntryOptions _tenantActiveEntryOptions = new()
    {
        Expiration = cachingOptions.Value.TenantStatusExpiration,
        LocalCacheExpiration = cachingOptions.Value.TenantStatusExpiration,
    };

    internal static string TenantActiveCacheKey(Guid tenantId) => $"catalog:tenant-active:{tenantId}";

    public async Task InvokeAsync(
        HttpContext context,
        ITenantSetter tenantSetter,
        ICatalogDbContext catalog,
        HybridCache cache)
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

        if (!await IsActiveTenantAsync(tenantId, catalog, cache, context.RequestAborted))
        {
            await WriteUnauthorizedAsync(context, InactiveOrUnknownTenantDetail);
            return;
        }

        tenantSetter.SetTenant(tenantId);

        await next(context);
    }

    private static bool IsKnownRole(string? role) =>
        role is not null && Enum.GetNames<UserRole>().Contains(role, StringComparer.Ordinal);

    private ValueTask<bool> IsActiveTenantAsync(
        Guid tenantId,
        ICatalogDbContext catalog,
        HybridCache cache,
        CancellationToken cancellationToken) =>
        cache.GetOrCreateAsync(
            TenantActiveCacheKey(tenantId),
            (catalog, tenantId),
            static async (state, token) =>
                await state.catalog.Tenants.AnyAsync(t => t.Id == state.tenantId && t.IsActive, token),
            _tenantActiveEntryOptions,
            cancellationToken: cancellationToken);

    private static Task WriteUnauthorizedAsync(HttpContext context, string detail) =>
        Results.Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Unauthorized",
                detail: detail)
            .ExecuteAsync(context);
}
