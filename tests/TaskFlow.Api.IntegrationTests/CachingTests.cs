using System.Net;
using System.Net.Http.Json;
using TaskFlow.Api.IntegrationTests.Infrastructure;
using TaskFlow.Application.Common;
using TaskFlow.Application.Features.Projects;
using static TaskFlow.Api.IntegrationTests.Infrastructure.ApiTestExtensions;

namespace TaskFlow.Api.IntegrationTests;

/// <summary>
/// Read endpoints are cached; these tests warm the cache first and then prove commands invalidate it and that
/// cached entries never cross tenants.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class CachingTests(ApiFactory factory)
{
    [Fact]
    public async Task List_IsFresh_AfterCreate()
    {
        var tenant = await factory.RegisterTenantAsync("cache");
        using var client = factory.CreateClient(tenant.AccessToken);

        var before = await GetListAsync(client); // warms the cache with an empty list
        Assert.Empty(before);

        var projectId = await client.CreateProjectAsync("Freshly created");

        var after = await GetListAsync(client);
        Assert.Equal(projectId, Assert.Single(after).Id);
    }

    [Fact]
    public async Task Details_AreFresh_AfterCommand()
    {
        var tenant = await factory.RegisterTenantAsync("cache");
        using var client = factory.CreateClient(tenant.AccessToken);

        var projectId = await client.CreateProjectAsync("Details cache");
        var taskId = await client.AddTaskAsync(projectId, "Complete me");

        var before = await GetDetailsAsync(client, projectId); // warms the cache
        Assert.Equal("Todo", Assert.Single(before.Tasks).Status);

        var complete = await client.PostAsync($"/api/projects/{projectId}/tasks/{taskId}/complete", content: null, Ct);
        Assert.Equal(HttpStatusCode.NoContent, complete.StatusCode);

        var after = await GetDetailsAsync(client, projectId);
        var task = Assert.Single(after.Tasks);
        Assert.Equal(taskId, task.Id);
        Assert.Equal("Done", task.Status);
    }

    [Fact]
    public async Task Cache_DoesNotLeak_AcrossTenants()
    {
        var tenantA = await factory.RegisterTenantAsync("cache-a");
        var tenantB = await factory.RegisterTenantAsync("cache-b");
        using var clientA = factory.CreateClient(tenantA.AccessToken);
        using var clientB = factory.CreateClient(tenantB.AccessToken);

        var projectId = await clientA.CreateProjectAsync("Tenant A cached project");

        // Cache A's list and A's details under the same logical keys B is about to use.
        Assert.Single(await GetListAsync(clientA));
        await GetDetailsAsync(clientA, projectId);

        Assert.Empty(await GetListAsync(clientB));

        var byId = await clientB.GetAsync($"/api/projects/{projectId}", Ct);
        Assert.Equal(HttpStatusCode.NotFound, byId.StatusCode);
        var problem = await ApiFactory.ReadProblemAsync(byId);
        Assert.Equal("Project.NotFound", problem.GetString("code"));

        // B's misses did not poison A's entries either.
        Assert.Equal(projectId, Assert.Single(await GetListAsync(clientA)).Id);
        Assert.Equal(projectId, (await GetDetailsAsync(clientA, projectId)).Id);
    }

    [Fact]
    public async Task Rename_Invalidates_ListAndDetails()
    {
        var tenant = await factory.RegisterTenantAsync("cache");
        using var client = factory.CreateClient(tenant.AccessToken);

        var projectId = await client.CreateProjectAsync("Old name");

        // Warm both cached views.
        Assert.Equal("Old name", Assert.Single(await GetListAsync(client)).Name);
        Assert.Equal("Old name", (await GetDetailsAsync(client, projectId)).Name);

        var rename = await client.PutAsJsonAsync($"/api/projects/{projectId}/name", new { name = "New name" }, Ct);
        Assert.Equal(HttpStatusCode.NoContent, rename.StatusCode);

        Assert.Equal("New name", Assert.Single(await GetListAsync(client)).Name);
        Assert.Equal("New name", (await GetDetailsAsync(client, projectId)).Name);
    }

    [Fact]
    public async Task CacheTagsToInvalidate_IsNotPartOfTheApiContract()
    {
        // Swagger: the server-side property must not appear in any request schema.
        using var anonymous = factory.CreateClient();
        var swagger = await anonymous.GetStringAsync("/swagger/v1/swagger.json", Ct);

        Assert.Contains("CreateProjectCommand", swagger, StringComparison.Ordinal);
        Assert.DoesNotContain("cacheTagsToInvalidate", swagger, StringComparison.OrdinalIgnoreCase);

        // Model binding: a client-supplied value is ignored (no 400), and invalidation still uses the server's tags.
        var tenant = await factory.RegisterTenantAsync("cache");
        using var client = factory.CreateClient(tenant.AccessToken);

        Assert.Empty(await GetListAsync(client)); // warm

        var create = await client.PostAsJsonAsync(
            "/api/projects",
            new { name = "Sneaky client", cacheTagsToInvalidate = new[] { "something-else" } },
            Ct);
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);

        Assert.Equal("Sneaky client", Assert.Single(await GetListAsync(client)).Name);
    }

    private static async Task<IReadOnlyList<ProjectSummaryResponse>> GetListAsync(HttpClient client)
    {
        var projects = (await client.GetFromJsonAsync<PagedResponse<ProjectSummaryResponse>>("/api/projects", Ct))?.Items;
        Assert.NotNull(projects);
        return projects;
    }

    private static async Task<ProjectDetailsResponse> GetDetailsAsync(HttpClient client, Guid projectId)
    {
        var details = await client.GetFromJsonAsync<ProjectDetailsResponse>($"/api/projects/{projectId}", Ct);
        Assert.NotNull(details);
        return details;
    }
}
