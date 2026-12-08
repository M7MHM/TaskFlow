using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Application.Abstractions;
using TaskFlow.Application.Caching;
using TaskFlow.Domain.Common;
using TaskFlow.Domain.Projects;

namespace TaskFlow.Application.Features.Projects;

public sealed record GetProjectByIdQuery(Guid ProjectId) : IRequest<Result<ProjectDetailsResponse>>;

internal sealed class GetProjectByIdQueryValidator : AbstractValidator<GetProjectByIdQuery>
{
    public GetProjectByIdQueryValidator()
    {
        RuleFor(query => query.ProjectId)
            .NotEmpty();
    }
}

internal sealed class GetProjectByIdQueryHandler(ITenantDbContext dbContext, ITenantCache cache)
    : IRequestHandler<GetProjectByIdQuery, Result<ProjectDetailsResponse>>
{
    public async Task<Result<ProjectDetailsResponse>> Handle(
        GetProjectByIdQuery request,
        CancellationToken cancellationToken)
    {
        // The DTO (or null for "not found in this tenant") is cached, never the Result.
        var project = await cache.GetOrCreateAsync(
            CacheTags.ProjectDetails(request.ProjectId),
            async ct => await LoadAsync(request.ProjectId, ct),
            tags: [CacheTags.Projects],
            cancellationToken);

        if (project is null)
        {
            return ProjectErrors.NotFound;
        }

        return project;
    }

    private async Task<ProjectDetailsResponse?> LoadAsync(Guid projectId, CancellationToken cancellationToken) =>
        await dbContext.Projects
            .AsNoTracking()
            .Where(p => p.Id == projectId)
            .Select(p => new ProjectDetailsResponse(
                p.Id,
                p.Name.Value,
                p.Description,
                p.IsArchived,
                p.CreatedAtUtc,
                p.Tasks
                    .OrderBy(t => t.CreatedAtUtc)
                    .Select(t => new TaskResponse(
                        t.Id,
                        t.Title.Value,
                        t.Status.ToString(),
                        t.Priority.ToString(),
                        t.DueDateUtc,
                        t.CompletedAtUtc,
                        t.CreatedAtUtc))
                    .ToList()))
            .SingleOrDefaultAsync(cancellationToken);
}
