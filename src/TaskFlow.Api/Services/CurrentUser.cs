using System.Security.Claims;
using Microsoft.IdentityModel.JsonWebTokens;
using TaskFlow.Application.Abstractions;
using TaskFlow.Domain.Users;

namespace TaskFlow.Api.Services;

internal sealed class CurrentUser(IHttpContextAccessor httpContextAccessor) : ICurrentUser
{
    private ClaimsPrincipal? Principal => httpContextAccessor.HttpContext?.User;

    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated == true;

    public Guid UserId =>
        Guid.TryParse(GetRequiredClaim(JwtRegisteredClaimNames.Sub), out var userId)
            ? userId
            : throw new InvalidOperationException($"The '{JwtRegisteredClaimNames.Sub}' claim is not a valid identifier.");

    public UserRole Role =>
        Enum.TryParse<UserRole>(GetRequiredClaim(CustomClaims.Role), out var role)
            ? role
            : throw new InvalidOperationException($"The '{CustomClaims.Role}' claim is not a valid role.");

    private string GetRequiredClaim(string claimType)
    {
        if (!IsAuthenticated)
        {
            throw new InvalidOperationException("The current request is not authenticated.");
        }

        return Principal!.FindFirst(claimType)?.Value
            ?? throw new InvalidOperationException($"The '{claimType}' claim is missing.");
    }
}
