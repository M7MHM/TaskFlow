using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Application.Abstractions;
using TaskFlow.Application.Common;
using TaskFlow.Application.Features.Auth;
using TaskFlow.Domain.Common;
using TaskFlow.Domain.Tenants;
using TaskFlow.Domain.Users;

namespace TaskFlow.Application.Features.Tenants;

public sealed record RegisterTenantCommand(
    string CompanyName,
    string Slug,
    string AdminFullName,
    string AdminEmail,
    string AdminPassword) : IRequest<Result<AuthResponse>>;

internal sealed class RegisterTenantCommandValidator : AbstractValidator<RegisterTenantCommand>
{
    public RegisterTenantCommandValidator()
    {
        RuleFor(command => command.CompanyName)
            .NotEmpty()
            .MaximumLength(100)
            .NoControlCharacters();

        RuleFor(command => command.Slug)
            .NotEmpty()
            .MaximumLength(50)
            .NoControlCharacters();

        RuleFor(command => command.AdminFullName)
            .NotEmpty()
            .MaximumLength(100)
            .NoControlCharacters();

        RuleFor(command => command.AdminEmail)
            .NotEmpty()
            .EmailAddress()
            .NoControlCharacters();

        RuleFor(command => command.AdminPassword)
            .NotEmpty()
            .MinimumLength(8)
            .NoControlCharacters();
    }
}

internal sealed class RegisterTenantCommandHandler(
    ICatalogDbContext dbContext,
    IPasswordHasher passwordHasher,
    IJwtTokenGenerator jwtTokenGenerator,
    TimeProvider timeProvider)
    : IRequestHandler<RegisterTenantCommand, Result<AuthResponse>>
{
    public async Task<Result<AuthResponse>> Handle(RegisterTenantCommand request, CancellationToken cancellationToken)
    {
        var utcNow = timeProvider.GetUtcNow().UtcDateTime;

        var tenantResult = Tenant.Create(request.CompanyName, request.Slug.Trim().ToLowerInvariant(), utcNow);
        if (tenantResult.IsFailure)
        {
            return tenantResult.Error;
        }

        var tenant = tenantResult.Value;

        var slugTaken = await dbContext.Tenants
            .AnyAsync(t => t.Slug == tenant.Slug, cancellationToken);

        if (slugTaken)
        {
            return TenantErrors.SlugAlreadyTaken;
        }

        var emailResult = Email.Create(request.AdminEmail);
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

        var userResult = User.Create(
            tenant.Id,
            email.Value,
            passwordHasher.Hash(request.AdminPassword),
            request.AdminFullName,
            UserRole.Admin,
            utcNow);

        if (userResult.IsFailure)
        {
            return userResult.Error;
        }

        var user = userResult.Value;

        dbContext.Tenants.Add(tenant);
        dbContext.Users.Add(user);
        await dbContext.SaveChangesAsync(cancellationToken);

        var accessToken = jwtTokenGenerator.Generate(user.Id, tenant.Id, user.Email.Value, user.Role);

        return new AuthResponse(accessToken, user.Id, tenant.Id, user.Email.Value, user.Role.ToString());
    }
}
