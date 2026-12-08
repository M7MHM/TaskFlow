using TaskFlow.Domain.Common;

namespace TaskFlow.Application.Features.Auth;

public static class AuthErrors
{
    public static readonly Error InvalidCredentials =
        Error.Unauthorized("Auth.InvalidCredentials", "The email or password is incorrect.");

    public static readonly Error TenantInactive =
        Error.Forbidden("Auth.TenantInactive", "The organization is inactive.");
}
