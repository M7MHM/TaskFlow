using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace TaskFlow.EndToEndTests;

/// <summary>Readiness against REAL dependencies: PostgreSQL and a RabbitMQ broker (Testcontainers).</summary>
[Collection(EndToEndCollection.Name)]
public sealed class ReadinessTests(EndToEndFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Api_IsReady_WithRealDatabaseAndBroker()
    {
        using var client = fixture.Api.CreateClient();

        var checks = await GetReadyChecksAsync(client);

        Assert.Equal("Healthy", checks["catalog-db"]);
        Assert.Equal("Healthy", checks["tenant-db"]);
        Assert.Equal("Healthy", checks["message-bus"]);
    }

    [Fact]
    public async Task Notifications_IsReady_WithRealDatabaseAndBroker()
    {
        using var client = fixture.NotificationsService.CreateClient();

        var checks = await GetReadyChecksAsync(client);

        Assert.Equal("Healthy", checks["notifications-db"]);
        Assert.Equal("Healthy", checks["message-bus"]);
    }

    private static async Task<Dictionary<string, string?>> GetReadyChecksAsync(HttpClient client)
    {
        // The bus may still be connecting right after start-up: readiness is allowed a short while to turn healthy.
        // Waits for the overall status, not for a 200: the API also answers 200 while its bus is only Degraded.
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(30);
        while (true)
        {
            var response = await client.GetAsync("/health/ready", Ct);
            var health = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
            if (health.GetProperty("status").GetString() == "Healthy" || DateTime.UtcNow >= deadline)
            {
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                return health.GetProperty("checks").EnumerateArray()
                    .ToDictionary(c => c.GetProperty("name").GetString()!, c => c.GetProperty("status").GetString());
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), Ct);
        }
    }
}
