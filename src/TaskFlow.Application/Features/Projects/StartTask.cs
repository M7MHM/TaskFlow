using System.Text.Json.Serialization;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Application.Abstractions;
using TaskFlow.Application.Caching;
using TaskFlow.Domain.Common;
using TaskFlow.Domain.Projects;

namespace TaskFlow.Application.Features.Projects;

public sealed record StartTaskCommand(Guid ProjectId, Guid TaskId) : IRequest<Result>, IInvalidatesCache
{
    [JsonIgnore]
    public IReadOnlyCollection<string> CacheTagsToInvalidate => [CacheTags.Projects];
}

internal sealed class StartTaskCommandValidator : AbstractValidator<StartTaskCommand>
{
    public StartTaskCommandValidator()
    {
        RuleFor(command => command.ProjectId)
            .NotEmpty();

        RuleFor(command => command.TaskId)
            .NotEmpty();
    }
}

internal sealed class StartTaskCommandHandler(ITenantDbContext dbContext)
    : IRequestHandler<StartTaskCommand, Result>
{
    public async Task<Result> Handle(StartTaskCommand request, CancellationToken cancellationToken)
    {
        var project = await dbContext.Projects
            .Include(p => p.Tasks)
            .SingleOrDefaultAsync(p => p.Id == request.ProjectId, cancellationToken);

        if (project is null)
        {
            return ProjectErrors.NotFound;
        }

        var result = project.StartTask(request.TaskId);
        if (result.IsFailure)
        {
            return result.Error;
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
