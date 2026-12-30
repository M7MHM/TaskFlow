using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Application.Abstractions;
using TaskFlow.Domain.Common;
using TaskFlow.Domain.Users;

namespace TaskFlow.Application.Features.Users;

public sealed record AddMemberCommand(string FullName, string Email, string Password) : IRequest<Result<Guid>>;

internal sealed class AddMemberCommandValidator : AbstractValidator<AddMemberCommand>
{
    public AddMemberCommandValidator()
    {
        RuleFor(command => command.FullName)
            .NotEmpty()
            .MaximumLength(100);

        RuleFor(command => command.Email)
            .NotEmpty()
            .EmailAddress();

        RuleFor(command => command.Password)
            .NotEmpty()
            .MinimumLength(8);
    }
}

internal sealed class AddMemberCommandHandler(
    ICatalogDbContext dbContext,
    ICurrentUser currentUser,
    ITenantProvider tenantProvider,
    IPasswordHasher passwordHasher,
    TimeProvider timeProvider)
    : IRequestHandler<AddMemberCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(AddMemberCommand request, CancellationToken cancellationToken)
    {
        if (currentUser.Role != UserRole.Admin)
        {
            return UserAccessErrors.AddMemberForbidden;
        }

        var emailResult = Email.Create(request.Email);
        if (emailResult.IsFailure)
        {
            return emailResult.Error;
        }

        var email = emailResult.Value;

        var emailTaken = await dbContext.Users
            .AnyAsync(u => u.Email == email, cancellationToken);

        if (emailTaken)
        {
            return UserErrors.EmailAlreadyInUse;
        }

        // The Catalog has no tenant filter or interceptor, so the tenant must be set explicitly here.
        var tenantId = tenantProvider.TenantId;

        var userResult = User.Create(
            tenantId,
            email.Value,
            passwordHasher.Hash(request.Password),
            request.FullName,
            UserRole.Member,
            timeProvider.GetUtcNow().UtcDateTime);

        if (userResult.IsFailure)
        {
            return userResult.Error;
        }

        var user = userResult.Value;

        dbContext.Users.Add(user);
        await dbContext.SaveChangesAsync(cancellationToken);

        return user.Id;
    }
}
