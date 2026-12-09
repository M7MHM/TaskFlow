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
    /// <summary>How many years in the past a due date may lie (back-dating a recently missed deadline is legitimate).</summary>
    internal const int MaxYearsInPast = 1;

    /// <summary>How many years ahead a due date may lie; anything later is almost certainly a typo (e.g. 3025).</summary>
    internal const int MaxYearsAhead = 10;

    public AddTaskCommandValidator(TimeProvider timeProvider)
    {
        RuleFor(command => command.ProjectId)
            .NotEmpty();

        RuleFor(command => command.Title)
            .NotEmpty()
            .MaximumLength(200);

        RuleFor(command => command.Priority)
            .IsInEnum();

        // "Now" is read at validation time (not once at construction) and from TimeProvider, so tests can pin it.
        RuleFor(command => command.DueDate)
            .Must(dueDate => IsWithinRange(dueDate!.Value, timeProvider.GetUtcNow()))
            .When(command => command.DueDate.HasValue)
            .WithMessage("Due date must be between one year ago and ten years from now.");
    }

    private static bool IsWithinRange(DateTimeOffset dueDate, DateTimeOffset now) =>
        dueDate >= now.AddYears(-MaxYearsInPast) && dueDate <= now.AddYears(MaxYearsAhead);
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
