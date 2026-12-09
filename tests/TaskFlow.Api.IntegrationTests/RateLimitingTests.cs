using System.Net;
using System.Net.Http.Json;
using TaskFlow.Api.IntegrationTests.Infrastructure;
using TaskFlow.Application.Features.Auth;
using static TaskFlow.Api.IntegrationTests.Infrastructure.ApiTestExtensions;

namespace TaskFlow.Api.IntegrationTests;

/// <summary>
/// The auth endpoints are rate limited per client IP. Runs on a host of its own with a low limit (the shared host's
/// limit is raised so the rest of the suite never hits it); TestServer gives every request the same client address.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class RateLimitingTests(ApiFactory factory)
{
    private const int PermitLimit = 3;

    [Fact]
    public async Task Login_BeyondTheLimit_Returns429_WithCode()
    {
        await using var limited = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("RateLimiting:Auth:PermitLimit", PermitLimit.ToString(System.Globalization.CultureInfo.InvariantCulture));
            builder.UseSetting("RateLimiting:Auth:Window", "00:10:00");
        });
        using var client = limited.CreateClient();

        var login = new LoginCommand($"nobody-{Guid.NewGuid():N}@unknown.test", "Wrong-Passw0rd!");

        for (var attempt = 1; attempt <= PermitLimit; attempt++)
        {
            var allowed = await client.PostAsJsonAsync("/api/auth/login", login, Ct);
            Assert.Equal(HttpStatusCode.Unauthorized, allowed.StatusCode); // reached the handler: wrong credentials
        }

        var rejected = await client.PostAsJsonAsync("/api/auth/login", login, Ct);

        Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
        Assert.True(rejected.Headers.Contains("Retry-After"), "A 429 should tell the client when to retry.");
        var problem = await ApiFactory.ReadProblemAsync(rejected);
        Assert.Equal("RateLimit.Exceeded", problem.GetString("code"));
    }

    [Fact]
    public async Task NonAuthEndpoints_AreNotLimitedByTheAuthPolicy()
    {
        await using var limited = factory.WithWebHostBuilder(builder =>
            builder.UseSetting("RateLimiting:Auth:PermitLimit", "1"));
        using var client = limited.CreateClient();

        for (var attempt = 0; attempt < 5; attempt++)
        {
            var health = await client.GetAsync("/health/live", Ct);
            Assert.Equal(HttpStatusCode.OK, health.StatusCode);
        }
    }
}
