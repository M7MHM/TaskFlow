using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace TaskFlow.EndToEndTests;

/// <summary>
/// The whole Phase 9 flow across two processes' worth of hosts and a real broker:
/// API (command, outbox, delivery to RabbitMQ) → RabbitMQ → Notifications service (inbox, consumer, own database)
/// → Notifications HTTP API (JWT from the API, tenant-scoped read).
/// </summary>
[Collection(EndToEndCollection.Name)]
public sealed class TaskCompletedFlowTests(EndToEndFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task CompletingATaskInTheApi_ProducesExactlyOneNotification_VisibleOnlyToThatTenant()
    {
        using var api = fixture.Api.CreateClient();

        var tenant = await RegisterTenantAsync(api, "e2e");
        var otherTenant = await RegisterTenantAsync(api, "e2e-other");

        api.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tenant.AccessToken);

        var projectId = await PostForIdAsync(api, "/api/projects", new { name = "End to end" });
        var taskId = await PostForIdAsync(api, $"/api/projects/{projectId}/tasks", new { title = "Ship phase 9", priority = "High" });

        var complete = await api.PostAsync($"/api/projects/{projectId}/tasks/{taskId}/complete", content: null, Ct);
        Assert.Equal(HttpStatusCode.NoContent, complete.StatusCode);

        // The token issued by the API is accepted as-is by the Notifications service.
        using var notifications = fixture.NotificationsService.CreateClient();
        notifications.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tenant.AccessToken);

        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(30);
        List<NotificationDto> received;
        while (true)
        {
            received = await GetNotificationsAsync(notifications);
            if (received.Count > 0)
            {
                break;
            }

            Assert.True(DateTime.UtcNow < deadline, "No notification arrived within 30 seconds.");
            await Task.Delay(TimeSpan.FromMilliseconds(250), Ct);
        }

        // Give a duplicate, if any, the chance to arrive before asserting there is exactly one.
        await Task.Delay(TimeSpan.FromSeconds(1), Ct);
        var notification = Assert.Single(await GetNotificationsAsync(notifications));

        Assert.Equal(taskId, notification.TaskId);
        Assert.Equal(projectId, notification.ProjectId);
        Assert.Equal("Task 'Ship phase 9' was completed.", notification.Message);

        // The other tenant's token sees none of it.
        notifications.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", otherTenant.AccessToken);
        Assert.Empty(await GetNotificationsAsync(notifications));
    }

    private static async Task<AuthDto> RegisterTenantAsync(HttpClient api, string prefix)
    {
        var suffix = Guid.NewGuid().ToString("N")[..12];

        var response = await api.PostAsJsonAsync(
            "/api/auth/register-tenant",
            new
            {
                companyName = $"Company {suffix}",
                slug = $"{prefix}-{suffix}",
                adminFullName = "E2E Admin",
                adminEmail = $"admin-{suffix}@{prefix}.test",
                adminPassword = "Str0ng-Passw0rd!",
            },
            Ct);

        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));

        var auth = await response.Content.ReadFromJsonAsync<AuthDto>(Ct);
        Assert.NotNull(auth);
        return auth;
    }

    private static async Task<Guid> PostForIdAsync(HttpClient api, string path, object body)
    {
        var response = await api.PostAsJsonAsync(path, body, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var created = await response.Content.ReadFromJsonAsync<IdDto>(Ct);
        Assert.NotNull(created);
        return created.Id;
    }

    private static async Task<List<NotificationDto>> GetNotificationsAsync(HttpClient notifications)
    {
        var response = await notifications.GetAsync("/api/notifications", Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        return await response.Content.ReadFromJsonAsync<List<NotificationDto>>(Ct) ?? [];
    }

    // Wire-format DTOs: the test talks to both services over HTTP only, like any client.
    private sealed record AuthDto(string AccessToken, Guid TenantId);

    private sealed record IdDto(Guid Id);

    private sealed record NotificationDto(Guid Id, Guid ProjectId, Guid TaskId, string Message, DateTime CreatedAtUtc);
}
