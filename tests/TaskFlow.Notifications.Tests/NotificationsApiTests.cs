using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using TaskFlow.Notifications.Endpoints;
using TaskFlow.Notifications.Persistence;
using TaskFlow.Notifications.Tests.Infrastructure;

namespace TaskFlow.Notifications.Tests;

/// <summary>
/// GET /api/notifications: JWT-protected with the API's settings, and scoped to the tenant in the token ONLY.
/// </summary>
[Collection(NotificationsCollection.Name)]
public sealed class NotificationsApiTests(NotificationsFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task EachTenant_SeesOnlyItsOwnNotifications_NewestFirst()
    {
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();

        var a1 = NotificationsFactory.NewEvent(tenantA, "A first");
        var b1 = NotificationsFactory.NewEvent(tenantB, "B only");
        var a2 = NotificationsFactory.NewEvent(tenantA, "A second");

        foreach (var integrationEvent in new[] { a1, b1, a2 })
        {
            await factory.PublishAndWaitAsync(integrationEvent, integrationEvent.EventId);
        }

        using var clientA = factory.CreateClient(factory.CreateToken(tenantA.ToString()));
        var forA = await clientA.GetFromJsonAsync<List<NotificationResponse>>("/api/notifications", Ct);

        Assert.NotNull(forA);
        Assert.Equal([a2.TaskId, a1.TaskId], forA.Select(n => n.TaskId));
        Assert.Equal("Task 'A second' was completed.", forA[0].Message);

        using var clientB = factory.CreateClient(factory.CreateToken(tenantB.ToString()));
        var forB = await clientB.GetFromJsonAsync<List<NotificationResponse>>("/api/notifications", Ct);

        Assert.NotNull(forB);
        Assert.Equal(b1.TaskId, Assert.Single(forB).TaskId);
    }

    [Fact]
    public async Task ATenantWithoutNotifications_GetsAnEmptyList()
    {
        using var client = factory.CreateClient(factory.CreateToken(Guid.NewGuid().ToString()));

        var notifications = await client.GetFromJsonAsync<List<NotificationResponse>>("/api/notifications", Ct);

        Assert.NotNull(notifications);
        Assert.Empty(notifications);
    }

    [Fact]
    public async Task ResponseSize_IsCappedBy_NotificationsMaxResults_NewestFirst()
    {
        var tenantId = Guid.NewGuid();
        var now = DateTime.UtcNow;
        var events = Enumerable.Range(0, 3).Select(i => NotificationsFactory.NewEvent(tenantId, $"Task {i}")).ToList();

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<NotificationsDbContext>();
            db.Notifications.AddRange(events.Select((e, i) => Notification.ForCompletedTask(e, now.AddSeconds(i))));
            await db.SaveChangesAsync(Ct);
        }

        await using var capped = factory.WithWebHostBuilder(builder =>
            builder.UseSetting("Notifications:MaxResults", "2"));
        using var client = capped.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", factory.CreateToken(tenantId.ToString()));

        var notifications = await client.GetFromJsonAsync<List<NotificationResponse>>("/api/notifications", Ct);

        Assert.NotNull(notifications);
        Assert.Equal([events[2].TaskId, events[1].TaskId], notifications.Select(n => n.TaskId));
    }

    [Fact]
    public async Task WithoutAToken_Returns401()
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/notifications", Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not-a-guid")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public async Task WithATokenWithoutAValidTenant_Returns401(string? tenantClaim)
    {
        using var client = factory.CreateClient(factory.CreateToken(tenantClaim));

        var response = await client.GetAsync("/api/notifications", Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task WithATokenSignedWithAnotherKey_Returns401()
    {
        var forged = factory.CreateToken(Guid.NewGuid().ToString(), signingSecret: new string('x', 48));
        using var client = factory.CreateClient(forged);

        var response = await client.GetAsync("/api/notifications", Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task HealthLive_IsAnonymous_AndRunsNoCheck()
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/health/live", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var health = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Empty(health.GetProperty("checks").EnumerateArray());
    }

    [Fact]
    public async Task HealthReady_IsAnonymous_AndReportsTheDatabaseAndTheBus()
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/health/ready", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var health = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var checks = health.GetProperty("checks").EnumerateArray()
            .ToDictionary(c => c.GetProperty("name").GetString()!, c => c.GetProperty("status").GetString());

        Assert.Equal("Healthy", checks["notifications-db"]);
        Assert.Equal("Healthy", checks["message-bus"]);
    }
}
