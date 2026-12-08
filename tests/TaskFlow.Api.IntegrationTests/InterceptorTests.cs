using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TaskFlow.Api.IntegrationTests.Infrastructure;
using TaskFlow.Application.Abstractions;
using TaskFlow.Application.Features.Projects;
using TaskFlow.Domain.Projects;
using TaskFlow.Infrastructure.Persistence;
using static TaskFlow.Api.IntegrationTests.Infrastructure.ApiTestExtensions;

namespace TaskFlow.Api.IntegrationTests;

/// <summary>
/// Second line of defense: even when code bypasses the tenant query filter (IgnoreQueryFilters), the SaveChanges
/// interceptor must refuse to modify or delete another tenant's rows.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class InterceptorTests(ApiFactory factory)
{
    private const string BlockedMessage = "Cross-tenant write blocked.";
    private const string OriginalName = "Interceptor target";

    [Fact]
    public async Task CrossTenantUpdate_IsBlocked_AndProjectIsUnchanged()
    {
        var (clientA, projectId, tenantB) = await ArrangeAsync();
        using var _ = clientA;

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = EnterTenant(scope, tenantB);

            var project = await db.Projects.IgnoreQueryFilters().SingleAsync(p => p.Id == projectId, Ct);
            Assert.True(project.Rename("Renamed across tenants").IsSuccess);

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync(Ct));
            Assert.Equal(BlockedMessage, ex.Message);
        }

        await AssertUnchangedAsync(clientA, projectId);
    }

    [Fact]
    public async Task CrossTenantDelete_IsBlocked_AndProjectStillExists()
    {
        var (clientA, projectId, tenantB) = await ArrangeAsync();
        using var _ = clientA;

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = EnterTenant(scope, tenantB);

            var project = await db.Projects.IgnoreQueryFilters().SingleAsync(p => p.Id == projectId, Ct);
            db.Projects.Remove(project);

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync(Ct));
            Assert.Equal(BlockedMessage, ex.Message);
        }

        await AssertUnchangedAsync(clientA, projectId);
    }

    [Fact]
    public async Task AddingTenantData_WithoutAResolvedTenant_IsBlocked()
    {
        // A scope with no tenant (like the outbox delivery service's background scope) may save the outbox tables, but
        // any tenant row still needs a resolved tenant: the interceptor fails closed instead of writing it unowned.
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TenantDbContext>();

        var project = Project.Create("No tenant", null, Guid.NewGuid(), DateTime.UtcNow).Value;
        db.Projects.Add(project);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync(Ct));
        Assert.Equal("Tenant has not been resolved for this request.", ex.Message);
    }

    private async Task<(HttpClient ClientA, Guid ProjectId, Guid TenantB)> ArrangeAsync()
    {
        var tenantA = await factory.RegisterTenantAsync("intercept-a");
        var tenantB = await factory.RegisterTenantAsync("intercept-b");

        var clientA = factory.CreateClient(tenantA.AccessToken);
        var projectId = await clientA.CreateProjectAsync(OriginalName);

        return (clientA, projectId, tenantB.TenantId);
    }

    /// <summary>Resolves the tenant context for <paramref name="tenantId"/> the same way the middleware does.</summary>
    private static TenantDbContext EnterTenant(AsyncServiceScope scope, Guid tenantId)
    {
        scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
        return scope.ServiceProvider.GetRequiredService<TenantDbContext>();
    }

    private static async Task AssertUnchangedAsync(HttpClient clientA, Guid projectId)
    {
        var details = await clientA.GetFromJsonAsync<ProjectDetailsResponse>($"/api/projects/{projectId}", Ct);

        Assert.NotNull(details);
        Assert.Equal(OriginalName, details.Name);
    }
}
