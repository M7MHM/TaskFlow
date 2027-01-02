using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace TaskFlow.EndToEndTests;

[Collection(EndToEndCollection.Name)]
public sealed class TracingTests(EndToEndFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task CompletingATask_IsOneTrace_UpToTheStoredNotification()
    {
        using var api = fixture.Api.CreateClient();
        var tenant = await RegisterTenantAsync(api);
        api.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tenant.AccessToken);
        var projectId = await PostForIdAsync(api, "/api/projects", new { name = "Tracing" });
        var taskId = await PostForIdAsync(api, $"/api/projects/{projectId}/tasks", new { title = "Trace me", priority = "High" });
        var traceId = ActivityTraceId.CreateRandom();

        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/projects/{projectId}/tasks/{taskId}/complete");
        request.Headers.Add("traceparent", $"00-{traceId}-{ActivitySpanId.CreateRandom()}-01");
        using var complete = await api.SendAsync(request, Ct);
        Assert.Equal(HttpStatusCode.NoContent, complete.StatusCode);

        await WaitForSpanAsync(traceId, span =>
            span.Source.Name == "MassTransit"
            && span.Kind == ActivityKind.Consumer
            && span.GetTagItem("tenant.id") is string tenantId
            && tenantId == tenant.TenantId.ToString());

        await WaitForSpanAsync(traceId, span =>
            span.Source.Name == "Npgsql"
            && span.GetTagItem("db.namespace") is "taskflow_notifications");
    }

    private async Task WaitForSpanAsync(ActivityTraceId traceId, Func<Activity, bool> predicate)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(30);

        while (true)
        {
            var spans = fixture.NotificationsSpans.InTrace(traceId);
            if (spans.Any(predicate))
            {
                return;
            }

            Assert.True(
                DateTime.UtcNow < deadline,
                $"No matching span. Got: {string.Join(", ", spans.Select(span => $"{span.Source.Name}/{span.DisplayName}"))}");
            await Task.Delay(TimeSpan.FromMilliseconds(100), Ct);
        }
    }

    private static async Task<AuthDto> RegisterTenantAsync(HttpClient api)
    {
        var suffix = Guid.NewGuid().ToString("N")[..12];

        var response = await api.PostAsJsonAsync(
            "/api/auth/register-tenant",
            new
            {
                companyName = $"Company {suffix}",
                slug = $"trace-{suffix}",
                adminFullName = "E2E Admin",
                adminEmail = $"admin-{suffix}@trace.test",
                adminPassword = "Str0ng-Passw0rd!",
            },
            Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<AuthDto>(Ct))!;
    }

    private static async Task<Guid> PostForIdAsync(HttpClient api, string path, object body)
    {
        var response = await api.PostAsJsonAsync(path, body, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<IdDto>(Ct))!.Id;
    }

    private sealed record AuthDto(string AccessToken, Guid TenantId);

    private sealed record IdDto(Guid Id);
}
