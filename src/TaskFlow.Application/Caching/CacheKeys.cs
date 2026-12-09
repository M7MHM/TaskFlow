namespace TaskFlow.Application.Caching;

/// <summary>
/// Logical cache keys (invalidation tags are in <see cref="CacheTags"/>). Tenant-agnostic on purpose:
/// <see cref="Abstractions.ITenantCache"/> scopes them to the current tenant, so never put a tenant id in a key.
/// </summary>
public static class CacheKeys
{
    /// <summary>One entry per page and filter: every parameter that changes the result must be part of the key.</summary>
    public static string ProjectsList(bool includeArchived, int page, int pageSize) =>
        $"projects:list:{includeArchived}:{page}:{pageSize}";

    public static string ProjectDetails(Guid id) => $"projects:details:{id}";
}
