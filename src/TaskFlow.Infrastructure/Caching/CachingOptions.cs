using System.ComponentModel.DataAnnotations;

namespace TaskFlow.Infrastructure.Caching;

/// <summary>Cache lifetimes (configuration section "Caching"). The defaults are the values used so far.</summary>
public sealed class CachingOptions
{
    public const string SectionName = "Caching";

    /// <summary>Lifetime of a cached entry in the shared (L2, Redis) cache.</summary>
    [Range(typeof(TimeSpan), "00:00:01", "1.00:00:00")]
    public TimeSpan Expiration { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Lifetime of the in-process (L1) copy. Kept short: it bounds how long another API instance may serve a stale copy
    /// after an invalidation it did not see.
    /// </summary>
    [Range(typeof(TimeSpan), "00:00:01", "1.00:00:00")]
    public TimeSpan LocalExpiration { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>
    /// How long the "tenant exists and is active" flag is cached: the longest a deactivated tenant's unexpired tokens
    /// keep working, and the shortest interval between catalog lookups for an active tenant.
    /// </summary>
    [Range(typeof(TimeSpan), "00:00:01", "01:00:00")]
    public TimeSpan TenantStatusExpiration { get; set; } = TimeSpan.FromSeconds(30);
}
