using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TaskFlow.Infrastructure.Persistence;

namespace TaskFlow.EndToEndTests;

/// <summary>A deactivated tenant gets the same rejection from the Notifications service as from the API.</summary>
[Collection(EndToEndCollection.Name)]
public sealed class TenantStatusTests(EndToEndFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ADeactivatedTenant_IsRejectedByNotifications_ExactlyLikeByTheApi()
    {
        using var api = fixture.Api.CreateClient();
        using var notifications = fixture.NotificationsService.CreateClient();

        var active = await RegisterTenantAsync(api);
        var deactivated = await RegisterTenantAsync(api);

        // Before its first request, so no cached status can hide the change.
        await using (var scope = fixture.Api.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<CatalogDbContext>().Tenants
                .Where(t => t.Id == deactivated.TenantId)
                .ExecuteUpdateAsync(setters => setters.SetProperty(t => t.IsActive, false), Ct);
        }

        var allowed = await GetAsync(notifications, "/api/notifications", active.AccessToken);
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);

        var fromApi = await GetAsync(api, "/api/projects", deactivated.AccessToken);
        var fromNotifications = await GetAsync(notifications, "/api/notifications", deactivated.AccessToken);

        Assert.Equal(HttpStatusCode.Unauthorized, fromNotifications.StatusCode);
        Assert.Equal(fromApi.StatusCode, fromNotifications.StatusCode);

        var detail = await ReadDetailAsync(fromNotifications);
        Assert.Equal("The organization is inactive or unknown.", detail);
        Assert.Equal(await ReadDetailAsync(fromApi), detail);
    }

    private static async Task<AuthDto> RegisterTenantAsync(HttpClient api)
    {
        var suffix = Guid.NewGuid().ToString("N")[..12];

        var response = await api.PostAsJsonAsync(
            "/api/auth/register-tenant",
            new
            {
                companyName = $"Company {suffix}",
                slug = $"status-{suffix}",
                adminFullName = "E2E Admin",
                adminEmail = $"admin-{suffix}@status.test",
                adminPassword = "Str0ng-Passw0rd!",
            },
            Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<AuthDto>(Ct))!;
    }

    private static Task<HttpResponseMessage> GetAsync(HttpClient client, string path, string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client.SendAsync(request, Ct);
    }

    private static async Task<string?> ReadDetailAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("detail").GetString();

    private sealed record AuthDto(string AccessToken, Guid TenantId);
}
