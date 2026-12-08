using System.Net;
using System.Net.Http.Json;
using TaskFlow.Notifications.Endpoints;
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
    public async Task Health_IsAnonymous()
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/health", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
