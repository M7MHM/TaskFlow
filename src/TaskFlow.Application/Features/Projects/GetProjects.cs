using MediatR;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Application.Abstractions;
using TaskFlow.Domain.Common;
using TaskFlow.Domain.Projects;

namespace TaskFlow.Application.Features.Projects;

public sealed record GetProjectsQuery(bool IncludeArchived = false)
    : IRequest<Result<IReadOnlyList<ProjectSummaryResponse>>>;

internal sealed class GetProjectsQueryHandler(ITenantDbContext dbContext)
    : IRequestHandler<GetProjectsQuery, Result<IReadOnlyList<ProjectSummaryResponse>>>
{
    public async Task<Result<IReadOnlyList<ProjectSummaryResponse>>> Handle(
        GetProjectsQuery request,
        CancellationToken cancellationToken)
    {
        var query = dbContext.Projects.AsNoTracking();

        if (!request.IncludeArchived)
        {
            query = query.Where(p => !p.IsArchived);
        }

        var projects = await query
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

        return Result.Success<IReadOnlyList<ProjectSummaryResponse>>(projects);
    }
}
