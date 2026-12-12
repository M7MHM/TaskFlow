using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using TaskFlow.Api.IntegrationTests.Infrastructure;
using static TaskFlow.Api.IntegrationTests.Infrastructure.ApiTestExtensions;

namespace TaskFlow.Api.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed class ValidationTests(ApiFactory factory)
{
    [Fact]
    public async Task CreateProject_WithEmptyName_Returns400_WithErrorsObject()
    {
        var tenant = await factory.RegisterTenantAsync("validation");
        using var client = factory.CreateClient(tenant.AccessToken);

        var response = await client.PostAsJsonAsync("/api/projects", new { name = "" }, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var problem = await ApiFactory.ReadProblemAsync(response);
        Assert.True(problem.TryGetProperty("errors", out var errors), "ValidationProblemDetails has no 'errors'.");
        Assert.Equal(JsonValueKind.Object, errors.ValueKind);
        Assert.NotEmpty(errors.EnumerateObject());
    }

    [Theory]
    [InlineData(11 * 365)] // more than ten years ahead
    [InlineData(-2 * 365)] // more than one year ago
    public async Task AddTask_WithDueDateOutOfRange_Returns400_ForDueDate(int daysFromNow)
    {
        var tenant = await factory.RegisterTenantAsync("validation");
        using var client = factory.CreateClient(tenant.AccessToken);
        var projectId = await client.CreateProjectAsync("Due dates");

        var response = await client.PostAsJsonAsync(
            $"/api/projects/{projectId}/tasks",
            new { title = "Far away", priority = "Low", dueDate = DateTimeOffset.UtcNow.AddDays(daysFromNow) },
            Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await ApiFactory.ReadProblemAsync(response);
        Assert.True(problem.GetProperty("errors").TryGetProperty("DueDate", out _), "Expected an error for DueDate.");
    }

    [Theory]
    [InlineData(-300)] // a recently missed deadline
    [InlineData(9 * 365)] // far, but within ten years
    public async Task AddTask_WithDueDateInRange_Returns201(int daysFromNow)
    {
        var tenant = await factory.RegisterTenantAsync("validation");
        using var client = factory.CreateClient(tenant.AccessToken);
        var projectId = await client.CreateProjectAsync("Due dates");

        await client.AddTaskAsync(projectId, "In range", dueDate: DateTimeOffset.UtcNow.AddDays(daysFromNow).ToString("O"));
    }
}
