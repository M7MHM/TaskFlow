using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.TestHost;
using TaskFlow.Notifications.Tests.Infrastructure;

namespace TaskFlow.Notifications.Tests;

/// <summary>GET /api/notifications follows the API's answer about the caller's tenant, and fails closed without one.</summary>
[Collection(NotificationsCollection.Name)]
public sealed class TenantStatusTests(NotificationsFactory factory)
{
    private const string Rejection = "The organization is inactive or unknown.";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ATenantTheApiRejects_Gets401_WithTheApisMessage()
    {
        var token = factory.CreateToken(Guid.NewGuid().ToString());
        AuthenticationHeaderValue? forwarded = null;

        var (status, problem) = await GetNotificationsAsync(token, request =>
        {
            forwarded = request.Headers.Authorization;
            return new HttpResponseMessage(HttpStatusCode.Unauthorized)
            {
                Content = JsonContent.Create(new ProblemDetails { Status = 401, Detail = Rejection }),
            };
        });

        Assert.Equal(HttpStatusCode.Unauthorized, status);
        Assert.Equal(Rejection, problem.Detail);
        Assert.Equal(new AuthenticationHeaderValue("Bearer", token), forwarded);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.TemporaryRedirect)]
    [InlineData(null)] // no connection at all
    public async Task WhenTheApiCannotAnswer_Returns503(HttpStatusCode? apiStatus)
    {
        var (status, _) = await GetNotificationsAsync(
            factory.CreateToken(Guid.NewGuid().ToString()),
            _ => apiStatus is { } code ? new HttpResponseMessage(code) : throw new HttpRequestException("Connection refused"));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, status);
    }

    private async Task<(HttpStatusCode Status, ProblemDetails Problem)> GetNotificationsAsync(
        string token,
        Func<HttpRequestMessage, HttpResponseMessage> api)
    {
        await using var service = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.StubTenantStatus(api)));
        using var client = service.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await client.GetAsync("/api/notifications", Ct);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(Ct);

        Assert.NotNull(problem);
        return (response.StatusCode, problem);
    }
}
