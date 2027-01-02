using System.Text.Json.Serialization;
using FluentValidation;
using MediatR;
using Microsoft.Extensions.Logging;
using TaskFlow.Application.Abstractions;
using TaskFlow.Application.Caching;
using TaskFlow.Application.Common;
using TaskFlow.Domain.Common;
using TaskFlow.Domain.Projects;

namespace TaskFlow.Application.Features.Projects;

public sealed record CreateProjectCommand(string Name, string? Description) : IRequest<Result<Guid>>, IInvalidatesCache
{
    [JsonIgnore]
    public IReadOnlyCollection<string> CacheTagsToInvalidate => [CacheTags.Projects];
}

internal sealed class CreateProjectCommandValidator : AbstractValidator<CreateProjectCommand>
{
    public CreateProjectCommandValidator()
    {
        RuleFor(command => command.Name)
            .NotEmpty()
            .MaximumLength(100)
            .NoControlCharacters();

        RuleFor(command => command.Description)
            .MaximumLength(1000)
            .NoControlCharacters();
    }
}

internal sealed class CreateProjectCommandHandler(
    ITenantDbContext dbContext,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    ILogger<CreateProjectCommandHandler> logger)
    : IRequestHandler<CreateProjectCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(CreateProjectCommand request, CancellationToken cancellationToken)
    {
        var utcNow = timeProvider.GetUtcNow().UtcDateTime;

        var projectResult = Project.Create(request.Name, request.Description, currentUser.UserId, utcNow);
        if (projectResult.IsFailure)
        {
            return projectResult.Error;
        }

        var project = projectResult.Value;

        dbContext.Projects.Add(project);
        await dbContext.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Project {ProjectId} created", project.Id);

        return project.Id;
    }
}
