using System.Text.Json.Serialization;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Application.Abstractions;
using TaskFlow.Application.Caching;
using TaskFlow.Domain.Common;
using TaskFlow.Domain.Projects;
using TaskFlow.Domain.Users;

namespace TaskFlow.Application.Features.Projects;

public sealed record ArchiveProjectCommand(Guid ProjectId) : IRequest<Result>, IInvalidatesCache
{
    [JsonIgnore]
    public IReadOnlyCollection<string> CacheTagsToInvalidate => [CacheTags.Projects];
}

internal sealed class ArchiveProjectCommandValidator : AbstractValidator<ArchiveProjectCommand>
{
    public ArchiveProjectCommandValidator()
    {
        RuleFor(command => command.ProjectId)
            .NotEmpty();
    }
}

internal sealed class ArchiveProjectCommandHandler(ITenantDbContext dbContext, ICurrentUser currentUser)
    : IRequestHandler<ArchiveProjectCommand, Result>
{
    public async Task<Result> Handle(ArchiveProjectCommand request, CancellationToken cancellationToken)
    {
        if (currentUser.Role != UserRole.Admin)
        {
            return ProjectAccessErrors.ArchiveForbidden;
        }

        var project = await dbContext.Projects
            .SingleOrDefaultAsync(p => p.Id == request.ProjectId, cancellationToken);

        if (project is null)
        {
            return ProjectErrors.NotFound;
        }

        var result = project.Archive();
        if (result.IsFailure)
        {
            return result.Error;
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
