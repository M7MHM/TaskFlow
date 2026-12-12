using System.Net;
using System.Text.Json;
using TaskFlow.Api.IntegrationTests.Infrastructure;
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
        var token = factory.CreateToken(tenantId: null);

        await AssertUnauthorizedAsync(token);
    }

    [Fact]
    public async Task ValidlySignedToken_WithEmptyTenantId_Returns401()
    {
        var token = factory.CreateToken(tenantId: Guid.Empty.ToString());

        await AssertUnauthorizedAsync(token);
    }

    [Theory]
    [InlineData("not-a-guid")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public async Task ValidlySignedToken_WithInvalidSubject_Returns401(string subject)
    {
        var tenant = await factory.RegisterTenantAsync("token-sub");
        var token = factory.CreateToken(tenant.TenantId.ToString(), subject: subject);

        var problem = await AssertUnauthorizedAsync(token);
        Assert.Equal("Token has no valid subject.", problem.GetString("detail"));
    }

    [Theory]
    [InlineData("Superuser")]
    [InlineData("admin")] // role names are exact
    [InlineData("1")] // numeric value of an enum member
    [InlineData(null)] // no role claim at all
    public async Task ValidlySignedToken_WithInvalidRole_Returns401(string? role)
    {
        var tenant = await factory.RegisterTenantAsync("token-role");
        var token = factory.CreateToken(tenant.TenantId.ToString(), role: role);

        var problem = await AssertUnauthorizedAsync(token);
        Assert.Equal("Token has no valid role.", problem.GetString("detail"));
    }

    private async Task<JsonElement> AssertUnauthorizedAsync(string token)
    {
        using var client = factory.CreateClient(token);

        var response = await client.GetAsync("/api/projects", Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        return await ApiFactory.ReadProblemAsync(response);
    }
}
