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
        // Defense in depth: the endpoint is Admin-only too, but the use case must not rely on the transport.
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

        // Emails are unique across ALL tenants, intentionally: login is by email only (no tenant picker), so one email
        // must identify exactly one user. A person in two organizations needs two addresses (or a future membership model).
        var emailTaken = await dbContext.Users
            .AnyAsync(u => u.Email == email, cancellationToken);

        if (emailTaken)
        {
            return UserErrors.EmailAlreadyInUse;
        }

        // The Catalog has no tenant SaveChanges interceptor, so the tenant is set explicitly here. It comes from
        // the validated token (via ITenantProvider), never from the request.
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
