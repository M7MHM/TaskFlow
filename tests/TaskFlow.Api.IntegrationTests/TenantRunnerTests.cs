using System.Net.Http.Json;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TaskFlow.Api.IntegrationTests.Infrastructure;
using TaskFlow.Application.Abstractions;
using TaskFlow.Application.Features.Projects;
using TaskFlow.Infrastructure.Persistence;
using static TaskFlow.Api.IntegrationTests.Infrastructure.ApiTestExtensions;

namespace TaskFlow.Api.IntegrationTests;

/// <summary>
/// <see cref="ITenantRunner"/> runs code as a given tenant outside an HTTP request, with the same isolation a request has.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class TenantRunnerTests(ApiFactory factory)
{
    private ITenantRunner Runner => factory.Services.GetRequiredService<ITenantRunner>();

    [Fact]
    public async Task RunningAsATenant_CanChangeItsData()
    {
        var tenant = await factory.RegisterTenantAsync("runner");
        using var client = factory.CreateClient(tenant.AccessToken);

        var projectId = await client.CreateProjectAsync("Old name");

        await Runner.RunAsync(
            tenant.TenantId,
            async (services, ct) =>
            {
                var result = await services.GetRequiredService<ISender>()
                    .Send(new RenameProjectCommand(projectId, "Renamed by a job"), ct);
                Assert.True(result.IsSuccess);
            },
            Ct);

        var details = await client.GetFromJsonAsync<ProjectDetailsResponse>($"/api/projects/{projectId}", Ct);
        Assert.NotNull(details);
        Assert.Equal("Renamed by a job", details.Name);
    }

    [Fact]
    public async Task RunningAsTwoTenants_EachSeesOnlyItsOwnProjects()
    {
        var tenantA = await factory.RegisterTenantAsync("runner-a");
        var tenantB = await factory.RegisterTenantAsync("runner-b");
        using var clientA = factory.CreateClient(tenantA.AccessToken);
        using var clientB = factory.CreateClient(tenantB.AccessToken);

        var projectA = await clientA.CreateProjectAsync("Owned by A");
        var projectB = await clientB.CreateProjectAsync("Owned by B");

        Assert.Equal([projectA], await ReadProjectIdsAsync(tenantA.TenantId));
        Assert.Equal([projectB], await ReadProjectIdsAsync(tenantB.TenantId));
    }

    [Fact]
    public async Task UnknownTenant_Throws_AndTheWorkIsNeverCalled()
    {
        var unknownTenantId = Guid.NewGuid();
        var called = false;

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Runner.RunAsync(
            unknownTenantId,
            (_, _) =>
            {
                called = true;
                return Task.CompletedTask;
            },
            Ct));

        Assert.Equal($"Tenant '{unknownTenantId}' does not exist.", ex.Message);
        Assert.False(called);
    }

    [Fact]
    public async Task DeactivatedTenant_CanStillBeRun()
    {
        var tenant = await factory.RegisterTenantAsync("runner-inactive");

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var catalog = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
            var entity = await catalog.Tenants.SingleAsync(t => t.Id == tenant.TenantId, Ct);

            Assert.True(entity.Deactivate().IsSuccess);
            await catalog.SaveChangesAsync(Ct);
        }

        var called = false;

        await Runner.RunAsync(
            tenant.TenantId,
            (_, _) =>
            {
                called = true;
                return Task.CompletedTask;
            },
            Ct);

        Assert.True(called);
    }

    private async Task<List<Guid>> ReadProjectIdsAsync(Guid tenantId)
    {
        List<Guid> ids = [];

        await Runner.RunAsync(
            tenantId,
            async (services, ct) => ids = await services.GetRequiredService<ITenantDbContext>()
                .Projects
                .Select(p => p.Id)
                .ToListAsync(ct),
            Ct);

        return ids;
    }
}
