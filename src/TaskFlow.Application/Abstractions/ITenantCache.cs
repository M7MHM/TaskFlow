namespace TaskFlow.Application.Abstractions;

/// <summary>
/// Cache for tenant-owned data.
/// </summary>
/// <remarks>
/// Every key and every tag is automatically scoped to the current tenant, so two tenants using the same logical
/// key never see each other's entries. Callers must never put a tenant id in keys or tags themselves.
/// With no resolved tenant the cache fails closed (throws) instead of falling back to a shared scope.
/// </remarks>
public interface ITenantCache
{
    /// <summary>
    /// Returns the cached value for <paramref name="key"/> in the current tenant, or runs
    /// <paramref name="factory"/>, caches its result (tagged with <paramref name="tags"/>) and returns it.
    /// </summary>
    ValueTask<T> GetOrCreateAsync<T>(
        string key,
        Func<CancellationToken, ValueTask<T>> factory,
        IReadOnlyCollection<string>? tags = null,
        CancellationToken cancellationToken = default);

    /// <summary>Invalidates every entry of the current tenant that was cached with <paramref name="tag"/>.</summary>
    ValueTask RemoveByTagAsync(string tag, CancellationToken cancellationToken = default);
}
