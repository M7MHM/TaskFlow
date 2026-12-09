using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using TaskFlow.Application.Abstractions;

namespace TaskFlow.Api.Middleware;

internal sealed class TenantResolutionMiddleware(RequestDelegate next)
{
    private const string InactiveOrUnknownTenantDetail = "The organization is inactive or unknown.";

    // 30 seconds: deactivating a tenant locks out its still-unexpired tokens within half a minute, while an active
    // tenant costs at most one catalog query per 30 seconds instead of one on every request.
    // LocalCacheExpiration is set too: left out, the in-process (L1) copy would use the app-wide default and outlive
    // the 30 seconds.
    private static readonly HybridCacheEntryOptions TenantActiveEntryOptions = new()
    {
        Expiration = TimeSpan.FromSeconds(30),
        LocalCacheExpiration = TimeSpan.FromSeconds(30),
    };

    /// <summary>
    /// Cache key of the "tenant exists and is active" flag. Catalog data, not tenant-owned data, so it lives in
    /// <see cref="HybridCache"/> directly rather than in <see cref="ITenantCache"/>.
    /// </summary>
    internal static string TenantActiveCacheKey(Guid tenantId) => $"catalog:tenant-active:{tenantId}";

    // The scoped services (ITenantSetter, ICatalogDbContext) are injected per request here, NOT through the
    // constructor: conventional middleware is constructed once (effectively a singleton), so a constructor dependency
    // would capture the first request's instances and leak them into every later request.
    public async Task InvokeAsync(
        HttpContext context,
        ITenantSetter tenantSetter,
        ICatalogDbContext catalog,
        HybridCache cache)
    {
        // [AllowAnonymous] endpoints (health, login, register-tenant) never use a tenant. Resolving one there would only
        // turn them into a 401 for callers that happen to send a token, so they skip tenant resolution entirely.
        if (context.GetEndpoint()?.Metadata.GetMetadata<IAllowAnonymous>() is not null)
        {
            await next(context);
            return;
        }

        // Anonymous callers: authorization decides (the fallback policy rejects them on every non-anonymous endpoint).
        if (context.User.Identity?.IsAuthenticated != true)
        {
            await next(context);
            return;
        }

        // The tenant comes ONLY from the validated token — never from a header, query string or body.
        var claim = context.User.FindFirst(CustomClaims.TenantId)?.Value;

        if (!Guid.TryParse(claim, out var tenantId) || tenantId == Guid.Empty)
        {
            await WriteUnauthorizedAsync(context, "Token has no valid tenant.");
            return;
        }

        // A valid signature only proves the token was issued with our key at some point: the tenant must also exist in
        // the catalog and still be active. Unknown and inactive get the same answer on purpose, so a caller cannot
        // probe which tenant ids exist.
        if (!await IsActiveTenantAsync(tenantId, catalog, cache, context.RequestAborted))
        {
            await WriteUnauthorizedAsync(context, InactiveOrUnknownTenantDetail);
            return;
        }

        tenantSetter.SetTenant(tenantId);

        await next(context);
    }

    private static ValueTask<bool> IsActiveTenantAsync(
        Guid tenantId,
        ICatalogDbContext catalog,
        HybridCache cache,
        CancellationToken cancellationToken) =>
        cache.GetOrCreateAsync(
            TenantActiveCacheKey(tenantId),
            (catalog, tenantId),
            static async (state, token) =>
                await state.catalog.Tenants.AnyAsync(t => t.Id == state.tenantId && t.IsActive, token),
            TenantActiveEntryOptions,
            cancellationToken: cancellationToken);

    private static Task WriteUnauthorizedAsync(HttpContext context, string detail) =>
        Results.Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Unauthorized",
                detail: detail)
            .ExecuteAsync(context);
}
