using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using OpenTelemetry;
using OpenTelemetry.Trace;
using TaskFlow.Api.IntegrationTests.Infrastructure;
using static TaskFlow.Api.IntegrationTests.Infrastructure.ApiTestExtensions;

namespace TaskFlow.Api.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed class TracingTests(ApiFactory factory)
{
    [Fact]
    public async Task ListingProjects_TracesTheRequestWithTenantAndUser_AndItsDatabaseQuery()
    {
        using var spans = new SpanCollector();
        var tenant = await factory.RegisterTenantAsync("trace-projects");
        await using var host = CreateHost(spans);
        using var client = host.CreateClient();
        var traceId = ActivityTraceId.CreateRandom();

        await GetAsync(client, "/api/projects", traceId, tenant.AccessToken);

        var request = await spans.WaitForAsync(traceId, span => span.Kind == ActivityKind.Server);
        Assert.Equal(tenant.TenantId.ToString(), request.GetTagItem("tenant.id"));
        Assert.Equal(tenant.UserId.ToString(), request.GetTagItem("user.id"));

        await spans.WaitForAsync(traceId, span =>
            span.Source.Name == "Npgsql"
            && span.GetTagItem("db.query.text") is string query
            && query.Contains("Projects", StringComparison.Ordinal));
    }

    [Fact]
    public async Task HealthChecks_AreNotTraced()
    {
        using var spans = new SpanCollector();
        var tenant = await factory.RegisterTenantAsync("trace-health");
        await using var host = CreateHost(spans);
        using var client = host.CreateClient();
        var healthTraceId = ActivityTraceId.CreateRandom();
        var projectsTraceId = ActivityTraceId.CreateRandom();

        await GetAsync(client, "/health/ready", healthTraceId);
        await GetAsync(client, "/api/projects", projectsTraceId, tenant.AccessToken);

        await spans.WaitForAsync(projectsTraceId, span => span.Kind == ActivityKind.Server);
        Assert.Empty(spans.InTrace(healthTraceId));
    }

    private WebApplicationFactory<Program> CreateHost(SpanCollector spans) =>
        factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.ConfigureOpenTelemetryTracerProvider(tracing => tracing.AddProcessor(spans))));

    private static async Task GetAsync(
        HttpClient client,
        string path,
        ActivityTraceId traceId,
        string? accessToken = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add("traceparent", $"00-{traceId}-{ActivitySpanId.CreateRandom()}-01");
        if (accessToken is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        }

        using var response = await client.SendAsync(request, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private sealed class SpanCollector : BaseProcessor<Activity>
    {
        private readonly ConcurrentQueue<Activity> _spans = new();

        public override void OnEnd(Activity data) => _spans.Enqueue(data);

        public IReadOnlyList<Activity> InTrace(ActivityTraceId traceId) =>
            _spans.Where(span => span.TraceId == traceId).ToList();

        public async Task<Activity> WaitForAsync(ActivityTraceId traceId, Func<Activity, bool> predicate)
        {
            var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);

            while (true)
            {
                var spans = InTrace(traceId);
                if (spans.FirstOrDefault(predicate) is { } match)
                {
                    return match;
                }

                Assert.True(
                    DateTime.UtcNow < deadline,
                    $"No matching span. Got: {string.Join(", ", spans.Select(span => $"{span.Source.Name}/{span.DisplayName}"))}");
                await Task.Delay(TimeSpan.FromMilliseconds(50), Ct);
            }
        }
    }
}
