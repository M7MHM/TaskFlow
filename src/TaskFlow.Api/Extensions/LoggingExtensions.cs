using System.Security.Claims;
using Microsoft.IdentityModel.JsonWebTokens;
using TaskFlow.Application.Abstractions;

namespace TaskFlow.Api.Extensions;

internal static class LoggingExtensions
{
    public static IDisposable? BeginRequestScope(this ILogger logger, ClaimsPrincipal user)
    {
        if (user.Identity?.IsAuthenticated != true)
        {
            return null;
        }

        return logger.BeginScope(
            "tenant.id:{tenant.id} user.id:{user.id}",
            user.FindFirst(CustomClaims.TenantId)?.Value,
            user.FindFirst(JwtRegisteredClaimNames.Sub)?.Value);
    }
}
