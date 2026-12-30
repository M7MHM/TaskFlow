using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Application.Abstractions;
using TaskFlow.Application.Caching;
using TaskFlow.Application.Common;
using TaskFlow.Domain.Common;
using TaskFlow.Domain.Projects;

namespace TaskFlow.Application.Features.Projects;

public sealed record GetProjectsQuery(int Page = 1, int PageSize = GetProjectsQuery.DefaultPageSize, bool IncludeArchived = false)
    : IRequest<Result<PagedResponse<ProjectSummaryResponse>>>
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    // Keeps (Page - 1) * PageSize below int overflow, which would send PostgreSQL a negative OFFSET.
    public const int MaxPage = 10_000;
}

internal sealed class GetProjectsQueryValidator : AbstractValidator<GetProjectsQuery>
{
    public GetProjectsQueryValidator()
    {
        RuleFor(query => query.Page)
            .InclusiveBetween(1, GetProjectsQuery.MaxPage);

        RuleFor(query => query.PageSize)
            .InclusiveBetween(1, GetProjectsQuery.MaxPageSize);
    }
}

internal sealed class GetProjectsQueryHandler(ITenantDbContext dbContext, ITenantCache cache)
    : IRequestHandler<GetProjectsQuery, Result<PagedResponse<ProjectSummaryResponse>>>
{
    public async Task<Result<PagedResponse<ProjectSummaryResponse>>> Handle(
        GetProjectsQuery request,
        CancellationToken cancellationToken)
    {
        var page = await cache.GetOrCreateAsync(
            CacheKeys.ProjectsList(request.IncludeArchived, request.Page, request.PageSize),
            async ct => await LoadAsync(request, ct),
            tags: [CacheTags.Projects],
            cancellationToken);

        return Result.Success(page);
    }

    private async Task<PagedResponse<ProjectSummaryResponse>> LoadAsync(
        GetProjectsQuery request,
        CancellationToken cancellationToken)
    {
        var query = dbContext.Projects.AsNoTracking();

        if (!request.IncludeArchived)
        {
            query = query.Where(p => !p.IsArchived);
        }

        var totalCount = await query.CountAsync(cancellationToken);

        // Id breaks ties between equal timestamps, so pages never overlap or skip rows.
        var items = await query
            .OrderByDescending(p => p.CreatedAtUtc)
            .ThenByDescending(p => p.Id)
            .Skip((request.Page - 1) * request.PageSize)
            .Take(request.PageSize)
            .Select(p => new ProjectSummaryResponse(
                p.Id,
                p.Name.Value,
                p.Description,
                p.IsArchived,
                p.Tasks.Count,
                p.Tasks.Count(t => t.Status == TaskItemStatus.Done),
                p.CreatedAtUtc))
            .ToListAsync(cancellationToken);

        return new PagedResponse<ProjectSummaryResponse>(items, request.Page, request.PageSize, totalCount);
    }
}
