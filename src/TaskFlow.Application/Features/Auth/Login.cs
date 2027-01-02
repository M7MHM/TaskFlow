using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Application.Abstractions;
using TaskFlow.Application.Common;
using TaskFlow.Domain.Common;
using TaskFlow.Domain.Users;

namespace TaskFlow.Application.Features.Auth;

public sealed record LoginCommand(string Email, string Password) : IRequest<Result<AuthResponse>>;

internal sealed class LoginCommandValidator : AbstractValidator<LoginCommand>
{
    public LoginCommandValidator()
    {
        RuleFor(command => command.Email)
            .NotEmpty()
            .EmailAddress()
            .NoControlCharacters();

        RuleFor(command => command.Password)
            .NotEmpty()
            .NoControlCharacters();
    }
}

internal sealed class LoginCommandHandler(
    ICatalogDbContext dbContext,
    IPasswordHasher passwordHasher,
    IJwtTokenGenerator jwtTokenGenerator)
    : IRequestHandler<LoginCommand, Result<AuthResponse>>
{
    public async Task<Result<AuthResponse>> Handle(LoginCommand request, CancellationToken cancellationToken)
    {
        var user = await FindUserAsync(request.Email, cancellationToken);

        var passwordMatches = passwordHasher.Verify(request.Password, user?.PasswordHash ?? passwordHasher.DecoyHash);

        if (user is null || !passwordMatches)
        {
            return AuthErrors.InvalidCredentials;
        }

        var tenant = await dbContext.Tenants
            .AsNoTracking()
            .SingleOrDefaultAsync(t => t.Id == user.TenantId, cancellationToken);

        if (tenant is null || !tenant.IsActive)
        {
            return AuthErrors.TenantInactive;
        }

        var accessToken = jwtTokenGenerator.Generate(user.Id, user.TenantId, user.Email.Value, user.Role);

        return new AuthResponse(accessToken, user.Id, user.TenantId, user.Email.Value, user.Role.ToString());
    }

    private async Task<User?> FindUserAsync(string address, CancellationToken cancellationToken)
    {
        var emailResult = Email.Create(address);
        if (emailResult.IsFailure)
        {
            return null;
        }

        var email = emailResult.Value;

        return await dbContext.Users
            .AsNoTracking()
            .SingleOrDefaultAsync(u => u.Email == email, cancellationToken);
    }
}
