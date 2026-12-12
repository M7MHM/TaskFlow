using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using TaskFlow.Api.IntegrationTests.Infrastructure;
using TaskFlow.Api.Middleware;
using TaskFlow.Infrastructure.Persistence;
using static TaskFlow.Api.IntegrationTests.Infrastructure.ApiTestExtensions;

namespace TaskFlow.Api.IntegrationTests;

/// <summary>
/// A valid signature is not enough: the tenant in the token must exist in the catalog and be active. These tokens are
/// signed with the test host's real key, as an attacker holding the key (or a deactivated tenant's user) would.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class ForgedTenantTests(ApiFactory factory)
{
    private const string InactiveOrUnknown = "The organization is inactive or unknown.";

    [Fact]
    public async Task ValidlySignedToken_ForAnUnknownTenant_CannotCreateAProject_AndNothingIsWritten()
    {
        var unknownTenantId = Guid.NewGuid();
        using var client = factory.CreateClient(factory.CreateToken(unknownTenantId.ToString()));

        var response = await client.PostAsJsonAsync("/api/projects", new { name = "Written under a ghost tenant" }, Ct);

        await AssertInactiveOrUnknownAsync(response);

        // Read past the tenant filter: no row may exist for that tenant id, whatever the request did.
        await using var scope = factory.Services.CreateAsyncScope();
        var written = await scope.ServiceProvider.GetRequiredService<TenantDbContext>()
            .Projects
            .IgnoreQueryFilters()
            .CountAsync(project => project.TenantId == unknownTenantId, Ct);

        Assert.Equal(0, written);
    }

    [Fact]
    public async Task ValidlySignedToken_ForAnUnknownTenant_CannotListProjects()
    {
        using var client = factory.CreateClient(factory.CreateToken(Guid.NewGuid().ToString()));

        var response = await client.GetAsync("/api/projects", Ct);

        await AssertInactiveOrUnknownAsync(response);
    }

    [Fact]
    public async Task TokenOfADeactivatedTenant_IsRejected_OnceItsCachedStatusIsGone()
    {
        var tenant = await factory.RegisterTenantAsync("deactivated");
        using var client = factory.CreateClient(tenant.AccessToken);

        // Valid while the tenant is active (this also caches its "active" status).
        var whileActive = await client.GetAsync("/api/projects", Ct);
        Assert.Equal(HttpStatusCode.OK, whileActive.StatusCode);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var catalog = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
            var entity = await catalog.Tenants.SingleAsync(t => t.Id == tenant.TenantId, Ct);

            Assert.True(entity.Deactivate().IsSuccess);
            await catalog.SaveChangesAsync(Ct);
        }

        // Still served from the cache: deactivation takes effect when the entry expires (at most 30 seconds). This
        // also proves the key removed below is the one the middleware really uses.
        var whileCached = await client.GetAsync("/api/projects", Ct);
        Assert.Equal(HttpStatusCode.OK, whileCached.StatusCode);

        // Instead of waiting out the TTL.
        await factory.Services.GetRequiredService<HybridCache>()
            .RemoveAsync(TenantResolutionMiddleware.TenantActiveCacheKey(tenant.TenantId), Ct);

        var afterDeactivation = await client.GetAsync("/api/projects", Ct);

        await AssertInactiveOrUnknownAsync(afterDeactivation);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    [InlineData("not-a-guid")]
    public async Task AnonymousEndpoint_WithAnAuthenticatedTokenWithoutAValidTenant_Returns200(string? tenantClaim)
    {
        using var client = factory.CreateClient(factory.CreateToken(tenantClaim));

        var response = await client.GetAsync("/health/live", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static async Task AssertInactiveOrUnknownAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);

        var problem = await ApiFactory.ReadProblemAsync(response);
        Assert.Equal(InactiveOrUnknown, problem.GetString("detail"));
    }
}
