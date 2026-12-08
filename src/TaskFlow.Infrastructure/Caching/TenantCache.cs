using Microsoft.Extensions.Caching.Hybrid;
using TaskFlow.Application.Abstractions;

namespace TaskFlow.Infrastructure.Caching;

/// <summary>
/// <see cref="ITenantCache"/> over <see cref="HybridCache"/>: prefixes every key and tag with the current tenant.
/// </summary>
/// <remarks>
/// The tenant is read from <see cref="ITenantProvider.TenantId"/> on every call, which throws when no tenant
/// has been resolved: the cache fails closed instead of ever reading or writing an unscoped entry.
/// </remarks>
internal sealed class TenantCache(HybridCache cache, ITenantProvider tenantProvider) : ITenantCache
{
    public ValueTask<T> GetOrCreateAsync<T>(
        string key,
        Func<CancellationToken, ValueTask<T>> factory,
        IReadOnlyCollection<string>? tags = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(factory);

        var prefix = TenantPrefix();

        return cache.GetOrCreateAsync(
            prefix + key,
            factory,
            tags: tags?.Select(tag => prefix + tag).ToArray(),
            cancellationToken: cancellationToken);
    }

    public ValueTask RemoveByTagAsync(string tag, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tag);

        return cache.RemoveByTagAsync(TenantPrefix() + tag, cancellationToken);
    }

    private string TenantPrefix() => $"tenant:{tenantProvider.TenantId}:";
}
