namespace TaskFlow.Application.Caching;

/// <summary>
/// Logical cache tags and keys. They are tenant-agnostic on purpose: <see cref="Abstractions.ITenantCache"/>
/// scopes them to the current tenant.
/// </summary>
public static class CacheTags
{
    /// <summary>Tag carried by every cached projection of projects and their tasks.</summary>
    public const string Projects = "projects";

    public static string ProjectsList(bool includeArchived) => $"projects:list:{includeArchived}";

    public static string ProjectDetails(Guid id) => $"projects:details:{id}";
}
