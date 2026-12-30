using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using TaskFlow.Api.IntegrationTests.Infrastructure;
using static TaskFlow.Api.IntegrationTests.Infrastructure.ApiTestExtensions;

namespace TaskFlow.Api.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed class HealthTests(ApiFactory factory)
{
    [Fact]
    public async Task Live_Returns200_WithoutRunningAnyCheck()
    {
        using var client = factory.CreateClient();

        var health = await GetHealthAsync(client, "/health/live", HttpStatusCode.OK);

        Assert.Equal("Healthy", health.GetProperty("status").GetString());
        Assert.Empty(health.GetProperty("checks").EnumerateArray());
    }

    [Fact]
    public async Task Ready_Returns200_WhenTheDependenciesAreUp_AndListsEachCheck()
    {
        using var client = factory.CreateClient();

        var health = await GetHealthAsync(client, "/health/ready", HttpStatusCode.OK);

        Assert.Equal("Healthy", health.GetProperty("status").GetString());
        var checks = health.GetProperty("checks").EnumerateArray()
            .ToDictionary(c => c.GetProperty("name").GetString()!, c => c.GetProperty("status").GetString());

        Assert.Equal("Healthy", checks["catalog-db"]);
        Assert.Equal("Healthy", checks["tenant-db"]);
        Assert.Equal("Healthy", checks["message-bus"]);
        Assert.DoesNotContain("redis", checks.Keys); // not configured in tests: memory-only cache
    }

    [Fact]
    public async Task Ready_Returns200_Degraded_WhenRedisIsDown()
    {
        await using var host = factory.WithUnreachableRedis();
        using var client = host.CreateClient();

        var health = await GetHealthAsync(client, "/health/ready", HttpStatusCode.OK);

        Assert.Equal("Degraded", health.GetProperty("status").GetString());
        var checks = health.GetProperty("checks").EnumerateArray()
            .ToDictionary(c => c.GetProperty("name").GetString()!, c => c.GetProperty("status").GetString());

        Assert.Equal("Degraded", checks["redis"]);
        Assert.Equal("Healthy", checks["catalog-db"]);
        Assert.Equal("Healthy", checks["tenant-db"]);
    }

    [Fact]
    public void MessageBusCheck_IsDegradedAtWorst()
    {
        var registrations = factory.Services.GetRequiredService<IOptions<HealthCheckServiceOptions>>().Value.Registrations;

        var messageBus = Assert.Single(registrations, r => r.Name == "message-bus");

        Assert.Equal(HealthStatus.Degraded, messageBus.FailureStatus);
    }

    [Theory]
    [InlineData("/health/live")]
    [InlineData("/health/ready")]
    public async Task Probes_AreAnonymous_AndIgnoreAnyToken(string path)
    {
        // A token with no tenant at all: tenant resolution must not run on the probes.
        using var client = factory.CreateClient(factory.CreateToken(tenantId: null));

        var response = await client.GetAsync(path, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Probes_AreNotInTheSwaggerDocument()
    {
        using var client = factory.CreateClient();

        var swagger = await client.GetStringAsync("/swagger/v1/swagger.json", Ct);

        Assert.DoesNotContain("/health", swagger, StringComparison.Ordinal);
    }

    private static async Task<JsonElement> GetHealthAsync(HttpClient client, string path, HttpStatusCode expected)
    {
        var response = await client.GetAsync(path, Ct);

        Assert.Equal(expected, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }
}
