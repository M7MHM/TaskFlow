using System.Net;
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

    private async Task AssertUnauthorizedAsync(string token)
    {
        using var client = factory.CreateClient(token);

        var response = await client.GetAsync("/api/projects", Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        await ApiFactory.ReadProblemAsync(response);
    }
}
