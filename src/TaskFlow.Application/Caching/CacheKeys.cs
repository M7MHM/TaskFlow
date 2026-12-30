namespace TaskFlow.Application.Caching;

public static class CacheKeys
{
    public static string ProjectsList(bool includeArchived, int page, int pageSize) =>
        $"projects:list:{includeArchived}:{page}:{pageSize}";

    public static string ProjectDetails(Guid id) => $"projects:details:{id}";
}
