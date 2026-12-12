using System.Net;
using System.Net.Http.Json;
using TaskFlow.Api.IntegrationTests.Infrastructure;
using TaskFlow.Application.Common;
using TaskFlow.Application.Features.Projects;
using static TaskFlow.Api.IntegrationTests.Infrastructure.ApiTestExtensions;

namespace TaskFlow.Api.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed class TenantIsolationTests(ApiFactory factory)
{
    [Fact]
    public async Task TenantB_CannotListTenantAProjects()
    {
        var tenantA = await factory.RegisterTenantAsync("iso-a");
        var tenantB = await factory.RegisterTenantAsync("iso-b");
        using var clientA = factory.CreateClient(tenantA.AccessToken);
        using var clientB = factory.CreateClient(tenantB.AccessToken);

        var projectId = await clientA.CreateProjectAsync("Tenant A secret project");

        var projectsA = (await clientA.GetFromJsonAsync<PagedResponse<ProjectSummaryResponse>>("/api/projects", Ct))?.Items;
        var projectsB = (await clientB.GetFromJsonAsync<PagedResponse<ProjectSummaryResponse>>("/api/projects", Ct))?.Items;

        Assert.NotNull(projectsA);
        Assert.Equal(projectId, Assert.Single(projectsA).Id);

        Assert.NotNull(projectsB);
        Assert.Empty(projectsB);
    }

    [Fact]
    public async Task TenantB_Gets404_OnEveryOperationAgainstTenantAProject_AndProjectIsUnchanged()
    {
        const string originalName = "Tenant A roadmap";

        var tenantA = await factory.RegisterTenantAsync("iso-a");
        var tenantB = await factory.RegisterTenantAsync("iso-b");
        using var clientA = factory.CreateClient(tenantA.AccessToken);
        using var clientB = factory.CreateClient(tenantB.AccessToken);

        var projectId = await clientA.CreateProjectAsync(originalName);
        var taskId = await clientA.AddTaskAsync(projectId, "Tenant A task");

        // GET details
        var get = await clientB.GetAsync($"/api/projects/{projectId}", Ct);
        await AssertNotFoundAsync(get);

        // POST task
        var addTask = await clientB.PostAsJsonAsync(
            $"/api/projects/{projectId}/tasks",
            new { title = "Injected by tenant B", priority = "High" },
            Ct);
        await AssertNotFoundAsync(addTask);

        // PUT name
        var rename = await clientB.PutAsJsonAsync(
            $"/api/projects/{projectId}/name",
            new { name = "Renamed by tenant B" },
            Ct);
        await AssertNotFoundAsync(rename);

        // POST complete
        var complete = await clientB.PostAsync(
            $"/api/projects/{projectId}/tasks/{taskId}/complete",
            content: null,
            Ct);
        await AssertNotFoundAsync(complete);

        // Tenant A's project is exactly as A left it.
        var details = await clientA.GetFromJsonAsync<ProjectDetailsResponse>($"/api/projects/{projectId}", Ct);

        Assert.NotNull(details);
        Assert.Equal(originalName, details.Name);
        var task = Assert.Single(details.Tasks);
        Assert.Equal(taskId, task.Id);
        Assert.Equal("Todo", task.Status);
        Assert.Null(task.CompletedAtUtc);
    }

    private static async Task AssertNotFoundAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);

        var problem = await ApiFactory.ReadProblemAsync(response);
        Assert.Equal("Project.NotFound", problem.GetString("code"));
    }
}
