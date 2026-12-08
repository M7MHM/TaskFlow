using System.Text.Json.Serialization;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Application.Abstractions;
using TaskFlow.Application.Caching;
using TaskFlow.Domain.Common;
using TaskFlow.Domain.Projects;

namespace TaskFlow.Application.Features.Projects;

public sealed record AddTaskCommand(
    Guid ProjectId,
    string Title,
    TaskPriority Priority,
    DateTimeOffset? DueDate) : IRequest<Result<Guid>>, IInvalidatesCache
{
    [JsonIgnore]
    public IReadOnlyCollection<string> CacheTagsToInvalidate => [CacheTags.Projects];
}

internal sealed class AddTaskCommandValidator : AbstractValidator<AddTaskCommand>
{
    public AddTaskCommandValidator()
    {
        RuleFor(command => command.ProjectId)
            .NotEmpty();

        RuleFor(command => command.Title)
            .NotEmpty()
            .MaximumLength(200);

        RuleFor(command => command.Priority)
            .IsInEnum();
    }
}

internal sealed class AddTaskCommandHandler(ITenantDbContext dbContext, TimeProvider timeProvider)
    : IRequestHandler<AddTaskCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(AddTaskCommand request, CancellationToken cancellationToken)
    {
        var project = await dbContext.Projects
            .Include(p => p.Tasks)
            .SingleOrDefaultAsync(p => p.Id == request.ProjectId, cancellationToken);

        if (project is null)
        {
            return ProjectErrors.NotFound;
        }

        var utcNow = timeProvider.GetUtcNow().UtcDateTime;

        var taskResult = project.AddTask(request.Title, request.Priority, request.DueDate?.UtcDateTime, utcNow);
        if (taskResult.IsFailure)
        {
            return taskResult.Error;
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        return taskResult.Value.Id;
    }
}
