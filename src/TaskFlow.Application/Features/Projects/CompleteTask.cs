using System.Text.Json.Serialization;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TaskFlow.Application.Abstractions;
using TaskFlow.Application.Caching;
using TaskFlow.Domain.Common;
using TaskFlow.Domain.Projects;

namespace TaskFlow.Application.Features.Projects;

public sealed record CompleteTaskCommand(Guid ProjectId, Guid TaskId) : IRequest<Result>, IInvalidatesCache
{
    [JsonIgnore]
    public IReadOnlyCollection<string> CacheTagsToInvalidate => [CacheTags.Projects];
}

internal sealed class CompleteTaskCommandValidator : AbstractValidator<CompleteTaskCommand>
{
    public CompleteTaskCommandValidator()
    {
        RuleFor(command => command.ProjectId)
            .NotEmpty();

        RuleFor(command => command.TaskId)
            .NotEmpty();
    }
}

internal sealed class CompleteTaskCommandHandler(
    ITenantDbContext dbContext,
    TimeProvider timeProvider,
    ILogger<CompleteTaskCommandHandler> logger)
    : IRequestHandler<CompleteTaskCommand, Result>
{
    public async Task<Result> Handle(CompleteTaskCommand request, CancellationToken cancellationToken)
    {
        var project = await dbContext.Projects
            .Include(p => p.Tasks)
            .SingleOrDefaultAsync(p => p.Id == request.ProjectId, cancellationToken);

        if (project is null)
        {
            return ProjectErrors.NotFound;
        }

        var utcNow = timeProvider.GetUtcNow().UtcDateTime;

        var result = project.CompleteTask(request.TaskId, utcNow);
        if (result.IsFailure)
        {
            return result.Error;
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Task {TaskId} completed in project {ProjectId}",
            request.TaskId,
            request.ProjectId);

        return Result.Success();
    }
}
