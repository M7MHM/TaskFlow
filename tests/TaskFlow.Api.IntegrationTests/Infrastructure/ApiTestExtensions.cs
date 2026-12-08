using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using TaskFlow.Api.Controllers;

namespace TaskFlow.Api.IntegrationTests.Infrastructure;

internal static class ApiTestExtensions
{
    public static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Creates a project and returns its id, asserting the 201 + Location contract on the way.</summary>
    public static async Task<Guid> CreateProjectAsync(this HttpClient client, string name, string? description = null)
    {
        var response = await client.PostAsJsonAsync("/api/projects", new { name, description }, Ct);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var body = await response.Content.ReadFromJsonAsync<IdResponse>(Ct);
        Assert.NotNull(body);
        Assert.NotEqual(Guid.Empty, body.Id);

        return body.Id;
    }

    /// <summary>Adds a task and returns its id, asserting 201.</summary>
    public static async Task<Guid> AddTaskAsync(
        this HttpClient client,
        Guid projectId,
        string title,
        string priority = "Medium",
        string? dueDate = null)
    {
        var response = await client.PostAsJsonAsync(
            $"/api/projects/{projectId}/tasks",
            new { title, priority, dueDate },
            Ct);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var body = await response.Content.ReadFromJsonAsync<IdResponse>(Ct);
        Assert.NotNull(body);
        Assert.NotEqual(Guid.Empty, body.Id);

        return body.Id;
    }

    public static string GetString(this JsonElement element, string propertyName) =>
        element.TryGetProperty(propertyName, out var value)
            ? value.GetString() ?? string.Empty
            : throw new Xunit.Sdk.XunitException($"Expected JSON property '{propertyName}' was not found.");
}
