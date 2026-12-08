using MediatR;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Application.Abstractions;
using TaskFlow.Application.Caching;
using TaskFlow.Domain.Common;
using TaskFlow.Domain.Projects;

namespace TaskFlow.Application.Features.Projects;

public sealed record GetProjectsQuery(bool IncludeArchived = false)
    : IRequest<Result<IReadOnlyList<ProjectSummaryResponse>>>;

internal sealed class GetProjectsQueryHandler(ITenantDbContext dbContext, ITenantCache cache)
    : IRequestHandler<GetProjectsQuery, Result<IReadOnlyList<ProjectSummaryResponse>>>
{
    public async Task<Result<IReadOnlyList<ProjectSummaryResponse>>> Handle(
        GetProjectsQuery request,
        CancellationToken cancellationToken)
    {
        // The response DTOs are cached (never the Result); invalidation happens in CacheInvalidationBehavior.
        var projects = await cache.GetOrCreateAsync<IReadOnlyList<ProjectSummaryResponse>>(
            CacheTags.ProjectsList(request.IncludeArchived),
            async ct => await LoadAsync(request.IncludeArchived, ct),
            tags: [CacheTags.Projects],
            cancellationToken);

        return Result.Success(projects);
    }

    private async Task<List<ProjectSummaryResponse>> LoadAsync(bool includeArchived, CancellationToken cancellationToken)
    {
        var query = dbContext.Projects.AsNoTracking();

        if (!includeArchived)
        {
            query = query.Where(p => !p.IsArchived);
        }

        return await query
            .OrderByDescending(p => p.CreatedAtUtc)
            .Select(p => new ProjectSummaryResponse(
                p.Id,
                p.Name.Value,
                p.Description,
                p.IsArchived,
                p.Tasks.Count,
                p.Tasks.Count(t => t.Status == TaskItemStatus.Done),
                p.CreatedAtUtc))
            .ToListAsync(cancellationToken);
    }
}
