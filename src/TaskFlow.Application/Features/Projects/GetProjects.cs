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
}

internal sealed class GetProjectsQueryValidator : AbstractValidator<GetProjectsQuery>
{
    public GetProjectsQueryValidator()
    {
        RuleFor(query => query.Page)
            .GreaterThanOrEqualTo(1);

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
        // The response DTOs are cached (never the Result); invalidation happens in CacheInvalidationBehavior.
        // Every page carries the same tag, so one command invalidates all cached pages at once.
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

        // Id breaks ties between projects created at the same instant, so pages never overlap or skip rows.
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
