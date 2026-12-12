using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using TaskFlow.Api.IntegrationTests.Infrastructure;
using TaskFlow.Application.Features.Projects;
using static TaskFlow.Api.IntegrationTests.Infrastructure.ApiTestExtensions;

namespace TaskFlow.Api.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed class ProjectFlowTests(ApiFactory factory)
{
    [Fact]
    public async Task CreateProject_AddTask_Start_Complete_DetailsShowDoneTaskWithUtcDueDate()
    {
        var tenant = await factory.RegisterTenantAsync("flow");
        using var client = factory.CreateClient(tenant.AccessToken);

        // Create project: 201 + Location pointing at the new resource.
        var create = await client.PostAsJsonAsync(
            "/api/projects",
            new { name = "Website relaunch", description = "Q4 launch" },
            Ct);

        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var created = await create.Content.ReadFromJsonAsync<Controllers.IdResponse>(Ct);
        Assert.NotNull(created);
        var projectId = created.Id;

        Assert.NotNull(create.Headers.Location);
        Assert.EndsWith($"/api/projects/{projectId}", create.Headers.Location.ToString(), StringComparison.OrdinalIgnoreCase);

        // Add task with a non-UTC offset: the API must normalize it to UTC. Relative to today: due dates must lie
        // within the allowed range (at most one year back), so a fixed calendar date would expire.
        var dueDay = DateTime.UtcNow.Date.AddDays(30);
        var taskId = await client.AddTaskAsync(
            projectId,
            "Ship landing page",
            priority: "High",
            dueDate: dueDay.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "T10:00:00+02:00");

        var start = await client.PostAsync($"/api/projects/{projectId}/tasks/{taskId}/start", content: null, Ct);
        Assert.Equal(HttpStatusCode.NoContent, start.StatusCode);

        var complete = await client.PostAsync($"/api/projects/{projectId}/tasks/{taskId}/complete", content: null, Ct);
        Assert.Equal(HttpStatusCode.NoContent, complete.StatusCode);

        // The Location header from the create call is the details endpoint.
        var details = await client.GetFromJsonAsync<ProjectDetailsResponse>(create.Headers.Location, Ct);

        Assert.NotNull(details);
        Assert.Equal(projectId, details.Id);
        var task = Assert.Single(details.Tasks);
        Assert.Equal(taskId, task.Id);
        Assert.Equal("Done", task.Status);
        Assert.Equal("High", task.Priority);
        Assert.NotNull(task.CompletedAtUtc);

        Assert.NotNull(task.DueDateUtc);
        Assert.Equal(DateTime.SpecifyKind(dueDay.AddHours(8), DateTimeKind.Utc), task.DueDateUtc.Value);
        Assert.Equal(DateTimeKind.Utc, task.DueDateUtc.Value.Kind);
    }

    [Fact]
    public async Task CompletingAnAlreadyCompletedTask_Returns409()
    {
        var tenant = await factory.RegisterTenantAsync("flow");
        using var client = factory.CreateClient(tenant.AccessToken);

        var projectId = await client.CreateProjectAsync("Double completion");
        var taskId = await client.AddTaskAsync(projectId, "Finish me once");

        var first = await client.PostAsync($"/api/projects/{projectId}/tasks/{taskId}/complete", content: null, Ct);
        Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);

        var second = await client.PostAsync($"/api/projects/{projectId}/tasks/{taskId}/complete", content: null, Ct);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);

        var problem = await ApiFactory.ReadProblemAsync(second);
        Assert.Equal("Task.AlreadyCompleted", problem.GetString("code"));
    }

    [Fact]
    public async Task ArchiveAsAdmin_Returns204_ThenAddingATask_Returns409()
    {
        var tenant = await factory.RegisterTenantAsync("flow");
        Assert.Equal("Admin", tenant.Role);
        using var client = factory.CreateClient(tenant.AccessToken);

        var projectId = await client.CreateProjectAsync("Legacy project");

        var archive = await client.PostAsync($"/api/projects/{projectId}/archive", content: null, Ct);
        Assert.Equal(HttpStatusCode.NoContent, archive.StatusCode);

        var addTask = await client.PostAsJsonAsync(
            $"/api/projects/{projectId}/tasks",
            new { title = "Too late", priority = "Low" },
            Ct);

        Assert.Equal(HttpStatusCode.Conflict, addTask.StatusCode);

        var problem = await ApiFactory.ReadProblemAsync(addTask);
        Assert.Equal("Project.Archived", problem.GetString("code"));
    }
}
