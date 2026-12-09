using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace TaskFlow.Notifications.Security;

/// <remarks>
/// Deliberately duplicated from the API (TaskFlow.Api/Extensions/AuthenticationExtensions +
/// TaskFlow.Infrastructure/Security/JwtOptions): the services share only TaskFlow.Contracts, so this service does not
/// reference the API's JWT code. Keep the validation rules identical in both copies.
/// </remarks>
public static class AuthenticationExtensions
{
    /// <summary>The claim carrying the caller's tenant id, as issued by the TaskFlow API.</summary>
    public const string TenantIdClaim = "tenant_id";

    public static IServiceCollection AddJwtAuthentication(this IServiceCollection services)
    {
        // ValidateOnStart: a missing, too short or publicly known signing secret stops the service at startup instead of
        // letting it accept tokens anyone could forge.
        services.AddOptions<JwtSettings>()
            .BindConfiguration(JwtSettings.SectionName)
            .ValidateDataAnnotations()
            .Validate(
                settings => !JwtSettings.IsPubliclyKnownSecret(settings.Secret),
                JwtSettings.MissingOrPubliclyKnownSecretMessage)
            .ValidateOnStart();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer();

        // Same validation rules as the API, so a token is valid here if and only if it is valid there.
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtSettings>>((bearer, settings) =>
            {
                var jwt = settings.Value;

                // Keep claim names as issued ("sub", "tenant_id", "role"), without the legacy SOAP-style mapping.
                bearer.MapInboundClaims = false;

                bearer.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwt.Issuer,
                    ValidateAudience = true,
                    ValidAudience = jwt.Audience,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = jwt.CreateSigningKey(),
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    ClockSkew = TimeSpan.FromSeconds(30),
                    NameClaimType = JwtRegisteredClaimNames.Sub,
                    RoleClaimType = "role",
                };
            });

        services.AddAuthorization();

        return services;
    }
}
