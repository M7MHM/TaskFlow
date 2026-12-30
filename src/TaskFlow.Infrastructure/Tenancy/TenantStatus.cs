using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Options;
using TaskFlow.Application.Abstractions;
using TaskFlow.Infrastructure.Caching;

namespace TaskFlow.Infrastructure.Tenancy;

internal sealed class TenantStatus(
    ICatalogDbContext catalog,
    HybridCache cache,
    IOptions<CachingOptions> cachingOptions) : ITenantStatus
{
    private readonly HybridCacheEntryOptions _tenantActiveEntryOptions = new()
    {
        Expiration = cachingOptions.Value.TenantStatusExpiration,
        LocalCacheExpiration = cachingOptions.Value.TenantStatusExpiration,
    };

    internal static string CacheKey(Guid tenantId) => $"catalog:tenant-active:{tenantId}";

    public ValueTask<bool> IsActiveAsync(Guid tenantId, CancellationToken cancellationToken = default) =>
        cache.GetOrCreateAsync(
            CacheKey(tenantId),
            (catalog, tenantId),
            static async (state, token) =>
                await state.catalog.Tenants.AnyAsync(t => t.Id == state.tenantId && t.IsActive, token),
            _tenantActiveEntryOptions,
            cancellationToken: cancellationToken);
}
