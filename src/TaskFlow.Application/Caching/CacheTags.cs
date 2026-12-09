namespace TaskFlow.Application.Caching;

/// <summary>
/// Logical cache tags (for invalidation; keys are in <see cref="CacheKeys"/>). Tenant-agnostic on purpose:
/// <see cref="Abstractions.ITenantCache"/> scopes them to the current tenant.
/// </summary>
public static class CacheTags
{
    /// <summary>Tag carried by every cached projection of projects and their tasks.</summary>
    public const string Projects = "projects";
}
