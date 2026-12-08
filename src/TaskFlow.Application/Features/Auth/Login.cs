using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Application.Abstractions;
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
            .EmailAddress();

        RuleFor(command => command.Password)
            .NotEmpty();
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
        var emailResult = Email.Create(request.Email);
        if (emailResult.IsFailure)
        {
            return AuthErrors.InvalidCredentials;
        }

        var email = emailResult.Value;

        var user = await dbContext.Users
            .AsNoTracking()
            .SingleOrDefaultAsync(u => u.Email == email, cancellationToken);

        if (user is null || !passwordHasher.Verify(request.Password, user.PasswordHash))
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
}
