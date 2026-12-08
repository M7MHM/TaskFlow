using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using TaskFlow.Api.IntegrationTests.Infrastructure;
using TaskFlow.Application.Abstractions;
using TaskFlow.Infrastructure.Security;
using static TaskFlow.Api.IntegrationTests.Infrastructure.ApiTestExtensions;

namespace TaskFlow.Api.IntegrationTests;

/// <summary>
/// Tokens that pass signature/issuer/audience/lifetime validation but carry no usable tenant must be rejected:
/// the tenant comes only from the token, so "no tenant" can never mean "all tenants".
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class TenantTokenTests(ApiFactory factory)
{
    [Fact]
    public async Task ValidlySignedToken_WithoutTenantId_Returns401()
    {
        var token = CreateToken(tenantId: null);

        await AssertUnauthorizedAsync(token);
    }

    [Fact]
    public async Task ValidlySignedToken_WithEmptyTenantId_Returns401()
    {
        var token = CreateToken(tenantId: Guid.Empty.ToString());

        await AssertUnauthorizedAsync(token);
    }

    private async Task AssertUnauthorizedAsync(string token)
    {
        using var client = factory.CreateClient(token);

        var response = await client.GetAsync("/api/projects", Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        await ApiFactory.ReadProblemAsync(response);
    }

    /// <summary>Builds a token with the app's real signing key, issuer and audience (so only the tenant is wrong).</summary>
    private string CreateToken(string? tenantId)
    {
        var jwt = factory.Services.GetRequiredService<IOptions<JwtOptions>>().Value;
        var now = DateTime.UtcNow;

        var claims = new Dictionary<string, object>
        {
            [JwtRegisteredClaimNames.Sub] = Guid.NewGuid().ToString(),
            [JwtRegisteredClaimNames.Email] = "ghost@nowhere.test",
            [CustomClaims.Role] = "Admin",
            [JwtRegisteredClaimNames.Jti] = Guid.NewGuid().ToString(),
        };

        if (tenantId is not null)
        {
            claims[CustomClaims.TenantId] = tenantId;
        }

        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = jwt.Issuer,
            Audience = jwt.Audience,
            IssuedAt = now,
            NotBefore = now,
            Expires = now.AddMinutes(5),
            SigningCredentials = new SigningCredentials(jwt.CreateSigningKey(), SecurityAlgorithms.HmacSha256),
            Claims = claims,
        });
    }
}
