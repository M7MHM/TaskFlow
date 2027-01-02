using System.Diagnostics;
using Microsoft.Extensions.Caching.Hybrid;
using TaskFlow.Application.Abstractions;

namespace TaskFlow.Infrastructure.Caching;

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
            (factory, activity: Activity.Current),
            static async (state, token) =>
            {
                Activity.Current = state.activity;
                return await state.factory(token);
            },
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
